using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ExamPlannerServer.controller;

[ApiController]
[Authorize(Roles = ApiRoles.Staff)]
[Route("api/v1/schedules/{scheduleId:int}/reviews")]
public sealed class ScheduleReviewsController(
    AppDbContext db,
    AdminSettings admins
) : ControllerBase
{
    public record Flag(
        DateOnly Date,
        string Kind,
        string Note
    );

    public record Submission(
        string Status,
        string Remarks,
        Flag[] Flags,
        string Revision,
        string Version
    );

    public record Row(
        int? TeacherId,
        string Name,
        bool CanLogin,
        string Status,
        string Remarks,
        Flag[] Flags,
        string Revision
    );

    public record Board(
        string Version,
        DateOnly[] Days,
        Row[] Rows
    );

    private int UserId =>
        int.TryParse(
            User.FindFirst(AuthClaims.UserId)?.Value,
            out var id
        ) ? id : 0;

    private static string Stamp(object value) =>
        Convert.ToHexString(
            SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(value)
            )
        );

    private static string Reviewed(
        string version,
        DateOnly[] days,
        Flag[] flags
    ) =>
        Stamp(new { version, days, flags });

    private async Task<Board> Read(
        int scheduleId,
        CancellationToken ct
    )
    {
        var sessions = await db.ExamSession
            .AsNoTracking()
            .Where(s => s.ScheduleId == scheduleId)
            .OrderBy(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.RowVersion,
                s.Date
            })
            .ToListAsync(ct);

        var version = string.Join(
            ",",
            sessions.Select(s => $"{s.Id}:{s.RowVersion}")
        );

        var dates = await db.ExamDay
            .AsNoTracking()
            .Where(d =>
                d.ScheduleId == scheduleId &&
                d.Usable
            )
            .Select(d => d.Date)
            .ToListAsync(ct);

        var days = dates
            .Select(DateOnly.FromDateTime)
            .Concat(sessions.Select(s => s.Date))
            .Distinct()
            .Order()
            .ToArray();

        var admin = User.IsInRole(ApiRoles.Admin);
        var userId = UserId;

        var accounts = await db.User
            .AsNoTracking()
            .Where(u =>
                u.Role == Role.Teacher &&
                (admin || u.Id == userId)
            )
            .OrderBy(u => u.Name)
            .ThenBy(u => u.Id)
            .Select(u => new
            {
                u.Name,
                u.Email,
                CanLogin = u.HashedPassword != "",
                TeacherId = (int?)u.Teacher!.Id
            })
            .ToListAsync(ct);

        var teachers = accounts
            .Where(u => !admins.IsAdmin(u.Email))
            .ToArray();

        var ids = teachers
            .Where(t => t.TeacherId.HasValue)
            .Select(t => t.TeacherId!.Value)
            .ToArray();

        var reviews = await db.ScheduleReview
            .AsNoTracking()
            .Where(r =>
                r.ScheduleId == scheduleId &&
                ids.Contains(r.TeacherId)
            )
            .ToDictionaryAsync(r => r.TeacherId, ct);

        var constraints = await db.TeacherConstraint
            .AsNoTracking()
            .Where(c =>
                ids.Contains(c.TeacherId) &&
                days.Contains(c.ConstraintDate)
            )
            .OrderBy(c => c.ConstraintDate)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

        var byTeacher = constraints
            .ToLookup(c => c.TeacherId);

        var rows = teachers.Select(t =>
        {
            var id = t.TeacherId ?? 0;

            reviews.TryGetValue(id, out var review);

            var flags = byTeacher[id]
                .Select(c =>
                    new Flag(
                        c.ConstraintDate,
                        c.ConstraintType == ConstraintType.MustToHave
                            ? "unavailable"
                            : "preferAvoid",
                        c.Note
                    )
                )
                .ToArray();

            var status =
                review?.Completed != true
                    ? "pending"
                    : review.ReviewedVersion !=
                      Reviewed(version, days, flags)
                        ? "recheck"
                        : review.Approved
                            ? "approved"
                            : "flagged";

            var remarks = review?.Remarks ?? "";

            return new Row(
                t.TeacherId,
                t.Name,
                t.CanLogin,
                status,
                remarks,
                flags,
                Stamp(new
                {
                    status,
                    remarks,
                    flags,
                    days
                })
            );
        }).ToArray();

        return new Board(version, days, rows);
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        int scheduleId,
        CancellationToken ct
    )
    {
        if (!await db.Schedule.AnyAsync(
                s => s.Id == scheduleId,
                ct
            ))
        {
            return NotFound(
                new ApiError(
                    ErrorCodes.ScheduleNotFound,
                    "Plan not found."
                )
            );
        }

        var board = await Read(scheduleId, ct);

        if (
            !User.IsInRole(ApiRoles.Admin) &&
            board.Rows.Length != 1
        )
        {
            return Forbid();
        }

        return Ok(board);
    }

    [HttpPut("me")]
    [Authorize(Roles = ApiRoles.Teacher)]
    public async Task<IActionResult> Save(
        int scheduleId,
        Submission input,
        CancellationToken ct
    )
    {
        try
        {
            await using var tx =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    ct
                );

            var plan = await db.Schedule
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    s => s.Id == scheduleId,
                    ct
                );

            if (plan is null)
            {
                return NotFound(
                    new ApiError(
                        ErrorCodes.ScheduleNotFound,
                        "Plan not found."
                    )
                );
            }

            if (plan.Approved)
            {
                return Conflict(
                    new ApiError(
                        ErrorCodes.ScheduleApproved,
                        "This plan is locked."
                    )
                );
            }

            var board = await Read(scheduleId, ct);

            if (board.Rows.Length != 1)
            {
                return Forbid();
            }

            var mine = board.Rows[0];

            if (
                input.Version != board.Version ||
                input.Revision != mine.Revision
            )
            {
                return Changed();
            }

            if (
                input.Status is not (
                    "approved" or "pending" or "flagged"
                ) ||
                input.Remarks is null ||
                input.Remarks.Length > 2000 ||
                input.Flags is null ||
                input.Flags.Any(f =>
                    f is null ||
                    !board.Days.Contains(f.Date) ||
                    f.Kind is not (
                        "unavailable" or "preferAvoid"
                    ) ||
                    f.Note is null ||
                    f.Note.Length > 500
                ) ||
                input.Flags.DistinctBy(f => f.Date).Count()
                    != input.Flags.Length
            )
            {
                return BadRequest(
                    new ApiError(
                        ErrorCodes.InvalidRequest,
                        "Check the status, dates and notes."
                    )
                );
            }

            var remarks = input.Remarks.Trim();

            var flags = input.Flags
                .OrderBy(f => f.Date)
                .Select(f =>
                    f with { Note = f.Note.Trim() }
                )
                .ToArray();

            if (
                input.Status == "flagged" &&
                remarks.Length == 0 &&
                flags.Length == 0
            )
            {
                return BadRequest(
                    new ApiError(
                        ErrorCodes.InvalidRequest,
                        "Describe the issue or flag a date."
                    )
                );
            }

            var teacher = await db.Teacher
                .SingleOrDefaultAsync(
                    t => t.UserId == UserId,
                    ct
                );

            if (teacher is null)
            {
                teacher = new Teacher
                {
                    UserId = UserId
                };

                db.Teacher.Add(teacher);
            }

            var review = await db.ScheduleReview
                .SingleOrDefaultAsync(
                    r =>
                        r.ScheduleId == scheduleId &&
                        r.TeacherId == teacher.Id,
                    ct
                );

            if (review is null)
            {
                review = new ScheduleReview
                {
                    ScheduleId = scheduleId,
                    Teacher = teacher
                };

                db.ScheduleReview.Add(review);
            }

            review.Approved =
                input.Status == "approved";

            review.Completed =
                input.Status != "pending";

            review.Remarks = remarks;

            review.ReviewedVersion = Reviewed(
                board.Version,
                board.Days,
                flags
            );

            var existing = await db.TeacherConstraint
                .Where(c =>
                    c.TeacherId == teacher.Id &&
                    board.Days.Contains(c.ConstraintDate)
                )
                .ToListAsync(ct);

            foreach (var flag in flags)
            {
                var item = existing.FirstOrDefault(
                    c => c.ConstraintDate == flag.Date
                );

                if (item is null)
                {
                    item = new TeacherConstraint
                    {
                        Teacher = teacher,
                        ConstraintDate = flag.Date
                    };

                    db.TeacherConstraint.Add(item);
                }
                else
                {
                    existing.Remove(item);
                }

                item.ConstraintType =
                    flag.Kind == "unavailable"
                        ? ConstraintType.MustToHave
                        : ConstraintType.NiceToHave;

                item.Note = flag.Note;
            }

            db.TeacherConstraint.RemoveRange(existing);

            await db.SaveChangesAsync(ct);

            var saved = await Read(scheduleId, ct);

            await tx.CommitAsync(ct);

            return Ok(saved);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }
        catch (DbUpdateException e) when (
            e.InnerException is PostgresException
            {
                SqlState: "23505" or "40001"
            }
        )
        {
            return Changed();
        }
        catch (PostgresException e) when (
            e.SqlState == "40001"
        )
        {
            return Changed();
        }
    }

    private IActionResult Changed() =>
        Conflict(
            new ApiError(
                "REVIEW_CHANGED",
                "The schedule or review changed. Reload the calendar before saving."
            )
        );
}