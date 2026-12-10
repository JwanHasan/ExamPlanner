using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using DatabaseConnection.repo;
using ExamPlannerServer.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

[ApiController]
[Route("api/v1/rooms")]
[Authorize(Roles = ApiRoles.Staff)] // students only see their own information (GET /students/me)
public class RoomsController(
    IRoomRepo rooms,
    IExamSessionRepo examSessions,
    ICampusRepo campuses
) : ControllerBase
{
    // GET /api/v1/rooms - every room, for the room list in the exam form.
    [HttpGet]
    public async Task<ActionResult<List<RoomDto>>> GetAll() =>
        (await rooms.GetAllAsync())
            .Select(r => new RoomDto(r.Id, r.Name, r.Capacity, r.CampusId, r.Campus.Name))
            .OrderBy(r => r.Campus)
            .ThenBy(r => r.Name)
            .ToList();

    // POST /api/v1/rooms - only exam planners can add rooms.
    [HttpPost]
    [Authorize(Roles = ApiRoles.Admin)]
    public async Task<IActionResult> Create([FromBody] CreateRoomRequest request)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0 || request.CampusId is null || request.Capacity is null or < 1)
            return BadRequest(new ApiError(ErrorCodes.InvalidRequest, "A room needs a name, a campus and a capacity of at least 1."));

        var campus = await campuses.GetCampusByIdAsyc(request.CampusId.Value);
        if (campus is null)
            return NotFound(new ApiError(ErrorCodes.CampusNotFound, $"Campus {request.CampusId} does not exist."));

        var existing = await rooms.GetAllAsync();
        if (existing.Any(r => r.CampusId == campus.Id && string.Equals(r.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new ApiError(ErrorCodes.RoomExists, $"Room {name} at campus {campus.Name} already exists."));

        var room = await rooms.AddAsync(campus.Id, request.Capacity.Value, name);
        return Created($"/api/v1/rooms/{room.Id}", new RoomDto(room.Id, room.Name, room.Capacity, campus.Id, campus.Name));
    }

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
                .Where(session =>
                    session.Date == date.Value &&
                    session.RoomId.HasValue
                )
                .Select(session =>
                    session.RoomId!.Value
                )
                .ToHashSet();
        }

        var query = roomList.AsEnumerable();

        if (date.HasValue)
        {
            query = query.Where(room =>
                !occupiedRoomIds.Contains(room.Id)
            );
        }

        if (!string.IsNullOrWhiteSpace(campus))
        {
            var wantedCampus = campus.Trim();

            query = query.Where(room =>
                string.Equals(
                    room.Campus.Name,
                    wantedCampus,
                    StringComparison.OrdinalIgnoreCase
                )
            );
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();

            query = query.Where(room =>
                room.Name.Contains(
                    term,
                    StringComparison.OrdinalIgnoreCase
                )
                ||
                room.Campus.Name.Contains(
                    term,
                    StringComparison.OrdinalIgnoreCase
                )
            );
        }

        var result = query
            .OrderBy(room => room.Campus.Name)
            .ThenBy(room => room.Name)
            .Select(room =>
                new AvailableRoomDto(
                    room.Id,
                    room.Name,
                    room.Campus.Name,
                    room.Capacity
                )
            )
            .ToList();

        return Ok(result);
    }
}