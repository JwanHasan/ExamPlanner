using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Planning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.controller;

public sealed record PreparePrioritiesRequest(
    Guid[] PlanningElementIds
);

public sealed record PriorityFactsDto(
    bool? CoTaught,
    bool? SmallSemester,
    bool? GraduatingStudents,
    bool? LargeClass
);

public sealed record ExamPriorityDto(
    PriorityItem Priority,
    PriorityFactsDto Facts
);

[ApiController]
[Authorize(Roles = ApiRoles.Admin)]
[Route("api/v1/planning")]
public sealed class ExamPrioritiesController(
    AppDbContext db,
    PlanningService planning
) : ControllerBase
{
    //Prepares assessment events without creating exam sessions.
    [HttpPost("schedules/{scheduleId:int}/priorities/prepare")]
    public Task<IActionResult> Prepare(
        int scheduleId,
        PreparePrioritiesRequest request,
        CancellationToken ct
    ) => Run(async () =>
    {
        if (request.PlanningElementIds is not { Length: > 0 })
        {
            throw new PlanningException(
                "Select at least one exam."
            );
        }

        var ids = request.PlanningElementIds
            .Distinct()
            .ToArray();

        var schedule = await db.Schedule
            .AsNoTracking()
            .SingleOrDefaultAsync(
                s => s.Id == scheduleId,
                ct
            )
            ?? throw new PlanningException(
                "Schedule not found.",
                404
            );

        if (schedule.Approved)
        {
            throw new PlanningException(
                "This exam plan is approved.",
                409
            );
        }

        var elements = await db.PlanningEducationElement
            .AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .Select(e => new
            {
                e.Id,
                EventId = (int?)e.AssessmentEvent!.Id,
                e.Oral,
                e.Project
            })
            .ToListAsync(ct);

        if (elements.Count != ids.Length)
        {
            throw new PlanningException(
                "One or more planning elements do not exist.",
                404
            );
        }

        var missing = elements
            .Where(e => e.EventId == null)
            .Select(e => new AssessmentEvent
            {
                PlanningElementId = e.Id,

                ExamType = e.Project
                    ? ExamType.Sep
                    : e.Oral
                        ? ExamType.Oral
                        : ExamType.Written,

                RequiredExamDays = 1
            })
            .ToArray();

        if (missing.Length > 0)
        {
            db.AssessmentEvent.AddRange(missing);

            await db.SaveChangesAsync(ct);
        }

        var eventIds = elements
            .Where(e => e.EventId.HasValue)
            .Select(e => e.EventId!.Value)
            .Concat(missing.Select(e => e.Id))
            .ToArray();

        var ranked = await planning.RankAsync(
            scheduleId,
            eventIds,
            ct
        );

        var facts = await db.PlanningEventFacts
            .AsNoTracking()
            .Where(f => eventIds.Contains(f.AssessmentEventId))
            .ToDictionaryAsync(
                f => f.AssessmentEventId,
                ct
            );

        return Ok(
            ranked.Select(p =>
            {
                facts.TryGetValue(
                    p.EventId,
                    out var f
                );

                return new ExamPriorityDto(
                    p,
                    new PriorityFactsDto(
                        f?.CoTaught,
                        f?.SmallSemester,
                        f?.GraduatingStudents,
                        f?.LargeClass
                    )
                );
            }).ToArray()
        );
    });

    [HttpPut("events/{eventId:int}/priority-facts")]
    public Task<IActionResult> SetFacts(
        int eventId,
        PriorityFactsDto request,
        CancellationToken ct
    ) => Run(async () =>
    {
        if (!await db.AssessmentEvent.AnyAsync(
                e => e.Id == eventId,
                ct
            ))
        {
            throw new PlanningException(
                "Event not found.",
                404
            );
        }

        var facts = await db.PlanningEventFacts.FindAsync(
            new object[] { eventId },
            ct
        );

        if (facts is null)
        {
            facts = new PlanningEventFacts
            {
                AssessmentEventId = eventId
            };

            db.PlanningEventFacts.Add(facts);
        }

        facts.CoTaught = request.CoTaught;
        facts.SmallSemester = request.SmallSemester;
        facts.GraduatingStudents = request.GraduatingStudents;
        facts.LargeClass = request.LargeClass;

        await db.SaveChangesAsync(ct);

        return NoContent();
    });

    private async Task<IActionResult> Run(
        Func<Task<IActionResult>> action
    )
    {
        try
        {
            return await action();
        }
        catch (PlanningException ex)
        {
            return StatusCode(
                ex.Status,
                new ApiError(
                    ErrorCodes.InvalidRequest,
                    ex.Message
                )
            );
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is Npgsql.PostgresException
            {
                SqlState: "23505" or "23503"
            })
        {
            return Conflict(
                new ApiError(
                    "PLANNING_DATA_CHANGED",
                    "The planning data changed. Reload and retry."
                )
            );
        }
    }
}