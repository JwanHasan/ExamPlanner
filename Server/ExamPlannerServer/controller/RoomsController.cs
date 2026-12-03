using ExamPlannerServer.Auth;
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
    IExamSessionRepo examSessions
) : ControllerBase
{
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