using DatabaseConnection.model;
using DatabaseConnection.repo;
using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// Rooms an exam can take place in, API_CONTRACT.md section 31. Everyone who is logged in can read them;
// only the exam planners can add them.
[ApiController]
[Route("api/v1/rooms")]
[Authorize]
public class RoomsController(IRoomRepo rooms, IExamSessionRepo examSessions, ICampusRepo campuses) : ControllerBase
{
    // GET /api/v1/rooms  (31.1)
    [HttpGet]
    public async Task<ActionResult<List<RoomDto>>> GetAll()
    {
        var campusNames = await CampusNamesAsync();
        return (await rooms.GetAllAsync())
            .Select(r => new RoomDto(r.Id, r.Name, r.Capacity, r.CampusId, CampusOf(r, campusNames)))
            .OrderBy(r => r.Campus)
            .ThenBy(r => r.Name)
            .ToList();
    }

    // POST /api/v1/rooms  (31.2)
    [HttpPost]
    [Authorize(Roles = AdminSettings.AdminRole)]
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

    // GET /api/v1/rooms/available?date=&campus=&search=  (31.3)
    [HttpGet("available")]
    public async Task<
        ActionResult<List<AvailableRoomDto>>
    > GetAvailableRooms(
        [FromQuery] DateOnly? date,
        [FromQuery] string? campus,
        [FromQuery] string? search
    )
    {
        var roomList = await rooms.GetAllAsync();
        var campusNames = await CampusNamesAsync();

        var occupiedRoomIds =
            new HashSet<int>();
        
        if (date.HasValue)
        {
            var sessions = await examSessions.GetAllAsync();

            occupiedRoomIds =
                sessions
                    .Where(
                        session =>
                            session.Date ==
                            date.Value
                    )
                    .Select(
                        session =>
                            session.RoomId
                    )
                    .ToHashSet();
        }
        
        var query = roomList.AsEnumerable();

        if (date.HasValue)
        {
            query =
                query.Where(
                    room =>
                        !occupiedRoomIds.Contains(
                            room.Id
                        )
                );
        }

        if (!string.IsNullOrWhiteSpace(campus))
        {
            var wantedCampus =
                campus.Trim();

            query =
                query.Where(
                    room =>
                        string.Equals(
                            CampusOf(room, campusNames),
                            wantedCampus,
                            StringComparison.OrdinalIgnoreCase
                        )
                );
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();

            query =
                query.Where(
                    room =>
                        room.Name.Contains(
                            term,
                            StringComparison.OrdinalIgnoreCase
                        )
                        ||
                        CampusOf(room, campusNames).Contains(
                            term,
                            StringComparison.OrdinalIgnoreCase
                        )
                );
        }
        
        var result =
            query
                .OrderBy(
                    room =>
                        CampusOf(room, campusNames)
                )
                .ThenBy(
                    room =>
                        room.Name
                )
                .Select(
                    room =>
                        new AvailableRoomDto(
                            room.Id,
                            room.Name,
                            CampusOf(room, campusNames),
                            room.Capacity
                        )
                )
                .ToList();
        
        return Ok(result);
    }

    // A room points at its campus by id; the API shows the campus name.
    private async Task<Dictionary<int, string>> CampusNamesAsync() =>
        (await campuses.GetAllAsync()).ToDictionary(c => c.Id, c => c.Name);

    private static string CampusOf(Room room, Dictionary<int, string> campusNames) =>
        campusNames.GetValueOrDefault(room.CampusId, "");
}