using DatabaseConnection.DBContext;
using DatabaseConnection.repo;
using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.controller;

[ApiController]
[Route("api/v1/rooms")]
[Authorize(Roles = ApiRoles.Staff)]
public class RoomsController(
    IRoomRepo rooms,
    IExamSessionRepo examSessions,
    AppDbContext db
) : ControllerBase
{
    //Gets all rooms
    [HttpGet]
    public async Task<ActionResult<List<RoomDto>>> GetAll()
    {
        return (await rooms.GetAllAsync())
            .Select(r => new RoomDto(
                r.Id,
                r.Name,
                r.Capacity,
                r.CampusId,
                r.Campus.Name
            ))
            .OrderBy(r => r.Campus)
            .ThenBy(r => r.Name)
            .ToList();
    }

    //Creates a room
    [HttpPost]
    [Authorize(Roles = ApiRoles.Admin)]
    public async Task<IActionResult> Create(
        [FromBody] CreateRoomRequest request,
        CancellationToken ct
    )
    {
        var name = request.Name?.Trim() ?? "";

        if (
            name.Length == 0 ||
            request.CampusId is null ||
            request.Capacity is null or < 1
        )
        {
            return BadRequest(
                new ApiError(
                    ErrorCodes.InvalidRequest,
                    "A room needs a name, a campus " +
                    "and a capacity of at least 1."
                )
            );
        }

        var campus = await db.Campuses
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == request.CampusId.Value,
                ct
            );

        if (campus is null)
        {
            return NotFound(
                new ApiError(
                    ErrorCodes.CampusNotFound,
                    $"Campus {request.CampusId} does not exist."
                )
            );
        }

        if (campus.IsVirtual)
        {
            return BadRequest(
                new ApiError(
                    ErrorCodes.InvalidRequest,
                    "A virtual campus does not need physical rooms."
                )
            );
        }

        if ((await rooms.GetAllAsync()).Any(
                r =>
                    r.CampusId == campus.Id &&
                    string.Equals(
                        r.Name.Trim(),
                        name,
                        StringComparison.OrdinalIgnoreCase
                    )
            ))
        {
            return Conflict(
                new ApiError(
                    ErrorCodes.RoomExists,
                    $"Room {name} at campus {campus.Name} already exists."
                )
            );
        }

        var room = await rooms.AddAsync(
            campus.Id,
            request.Capacity.Value,
            name
        );

        return Created(
            $"/api/v1/rooms/{room.Id}",

            new RoomDto(
                room.Id,
                room.Name,
                room.Capacity,
                campus.Id,
                campus.Name
            )
        );
    }

    //Search and filter available rooms
    [HttpGet("available")]
    public async Task<ActionResult<List<AvailableRoomDto>>>
        GetAvailableRooms(
            [FromQuery] DateOnly? date,
            [FromQuery] string? campus,
            [FromQuery] string? search
        )
    {
        var roomList = await rooms.GetAllAsync();

        var occupiedRoomIds = new HashSet<int>();

        if (date.HasValue)
        {
            var sessions =
                await examSessions.GetAllAsync();

            occupiedRoomIds = sessions
                .Where(s =>
                    s.Date == date.Value &&
                    s.RoomId.HasValue
                )
                .Select(s => s.RoomId!.Value)
                .ToHashSet();
        }

        var query = roomList.AsEnumerable();

        if (date.HasValue)
        {
            query = query.Where(
                r => !occupiedRoomIds.Contains(r.Id)
            );
        }

        if (!string.IsNullOrWhiteSpace(campus))
        {
            var wantedCampus = campus.Trim();

            query = query.Where(r =>
                string.Equals(
                    r.Campus.Name,
                    wantedCampus,
                    StringComparison.OrdinalIgnoreCase
                )
            );
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();

            query = query.Where(r =>
                r.Name.Contains(
                    term,
                    StringComparison.OrdinalIgnoreCase
                )
                ||
                r.Campus.Name.Contains(
                    term,
                    StringComparison.OrdinalIgnoreCase
                )
            );
        }

        return Ok(
            query
                .OrderBy(r => r.Campus.Name)
                .ThenBy(r => r.Name)
                .Select(r =>
                    new AvailableRoomDto(
                        r.Id,
                        r.Name,
                        r.Campus.Name,
                        r.Capacity
                    )
                )
                .ToList()
        );
    }

    //Matching exam to room
    [HttpGet("matching")]
    public async Task<IActionResult> GetMatching(
        [FromQuery] Guid planningElementId,
        [FromQuery] DateOnly date,
        [FromQuery] int? excludeSessionId,
        CancellationToken ct
    )
    {
        if (
            planningElementId == Guid.Empty ||
            date == default
        )
        {
            return BadRequest(
                new ApiError(
                    ErrorCodes.InvalidRequest,
                    "Choose a planning element and a date."
                )
            );
        }

        //Retrieve the exam's campus and the reported number of registrations.
        var element = await db.PlanningEducationElement
            .AsNoTracking()
            .Where(e => e.Id == planningElementId)
            .Select(e => new
            {
                e.CampusId,
                Campus = e.Campus.Name,
                e.Campus.IsVirtual,
                e.ActivityOffering,
                e.ExecutionElementCount
            })
            .SingleOrDefaultAsync(ct);

        if (element is null)
        {
            return NotFound(
                new ApiError(
                    ErrorCodes.PlanningElementNotFound,
                    $"Planning element {planningElementId} does not exist."
                )
            );
        }

        //The current importer strips these suffixes from the campus name.
        var isVirtual =
            element.IsVirtual ||

            element.ActivityOffering.Contains(
                "(online)",
                StringComparison.OrdinalIgnoreCase
            ) ||

            element.ActivityOffering.Contains(
                "(e-læring)",
                StringComparison.OrdinalIgnoreCase
            );

        //Count distinct students imported through the Opslagsark.
        var registered = await db.Enrollment
            .AsNoTracking()
            .Where(e =>
                e.PlanningElementId == planningElementId
            )
            .Select(e => e.StudentId)
            .Distinct()
            .CountAsync(ct);

        int? assigned = null;

        //Find rooms occupied on the selected date.
        var occupied = db.ExamSession
            .AsNoTracking()
            .Where(s =>
                s.Date == date &&
                s.RoomId.HasValue
            );

        if (excludeSessionId is int sessionId)
        {
            //An exam must not conflict with its own room reservation when being edited.
            occupied = occupied.Where(
                s => s.Id != sessionId
            );

            //If an existing session has explicitly assigned students, use its allocation.
            var count = await db.StudentExamAssignment
                .AsNoTracking()
                .Where(a =>
                    a.ExamSessionId == sessionId &&

                    a.ExamSession
                        .AssessmentEvent
                        .PlanningElementId == planningElementId
                )
                .Select(a => a.StudentId)
                .Distinct()
                .CountAsync(ct);

            if (count > 0)
            {
                assigned = count;
            }
        }

        var occupiedIds = (
            await occupied
                .Select(s => s.RoomId!.Value)
                .Distinct()
                .ToListAsync(ct)
        ).ToHashSet();

        //Virtual campuses do not require physical room assignments.
        var physicalRooms = await db.Room
            .AsNoTracking()
            .Where(r => !r.Campus.IsVirtual)
            .OrderBy(r => r.Campus.Name)
            .ThenBy(r => r.Name)
            .Select(r => new RoomDto(
                r.Id,
                r.Name,
                r.Capacity,
                r.CampusId,
                r.Campus.Name
            ))
            .ToListAsync(ct);

        var availableIds = physicalRooms
            .Where(r => !occupiedIds.Contains(r.Id))
            .Select(r => r.Id)
            .ToArray();

        return Ok(new
        {
            campusId = element.CampusId,
            campus = element.Campus,
            isVirtual,
            registeredStudentCount = registered,
            reportedRegistrationCount = Math.Max(
                0,
                element.ExecutionElementCount
            ),
            assignedStudentCount = assigned,
            rooms = physicalRooms,
            availableRoomIds = availableIds
        });
    }
}