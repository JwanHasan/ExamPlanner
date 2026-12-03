using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using ExamPlannerServer.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// Exam plans (Schedule) and their exams (ExamSession), API_CONTRACT.md sections 13 and 15.
// Everyone who is logged in can read them; only the exam planners can change them.
[ApiController]
[Route("api/v1/schedules")]
[Authorize(Roles = ApiRoles.Staff)] // students only see their own information (GET /students/me)
public class SchedulesController(IScheduleService schedules) : ControllerBase
{
    // GET /api/v1/schedules  (13.2)
    [HttpGet]
    public async Task<ActionResult<List<ScheduleSummaryDto>>> GetAll() => await schedules.GetAllAsync();

    // GET /api/v1/schedules/current  (13.3)
    [HttpGet("current")]
    public async Task<IActionResult> GetCurrent()
    {
        var schedule = await schedules.GetCurrentAsync();
        return schedule is null
            ? NotFound(new ApiError(ErrorCodes.NoCurrentSchedule, "There is no exam plan yet."))
            : Ok(schedule);
    }

    // GET /api/v1/schedules/7  (13.4)
    [HttpGet("{scheduleId:int}")]
    public async Task<IActionResult> Get(int scheduleId)
    {
        var schedule = await schedules.GetAsync(scheduleId);
        return schedule is null
            ? NotFound(new ApiError(ErrorCodes.ScheduleNotFound, $"Exam plan {scheduleId} does not exist."))
            : Ok(schedule);
    }

    // POST /api/v1/schedules  (13.1)
    [HttpPost]
    [Authorize(Roles = AdminSettings.AdminRole)]
    public Task<IActionResult> Create([FromBody] CreateScheduleRequest request) =>
        Run(async () =>
        {
            var schedule = await schedules.CreateAsync(request);
            return Created($"/api/v1/schedules/{schedule.Id}", schedule);
        });

    // POST /api/v1/schedules/7/sessions  (13.5)
    [HttpPost("{scheduleId:int}/sessions")]
    [Authorize(Roles = AdminSettings.AdminRole)]
    public Task<IActionResult> AddSession(int scheduleId, [FromBody] CreateSessionRequest request) =>
        Run(async () =>
        {
            var session = await schedules.AddSessionAsync(scheduleId, request);
            return Created($"/api/v1/schedules/{scheduleId}/sessions/{session.Id}", session);
        });

    // PATCH /api/v1/schedules/7/sessions/31  (15.1)
    [HttpPatch("{scheduleId:int}/sessions/{sessionId:int}")]
    [Authorize(Roles = AdminSettings.AdminRole)]
    public Task<IActionResult> UpdateSession(int scheduleId, int sessionId, [FromBody] UpdateSessionRequest request) =>
        Run(async () => Ok(await schedules.UpdateSessionAsync(scheduleId, sessionId, request)));

    // DELETE /api/v1/schedules/7/sessions/31  (15.2)
    [HttpDelete("{scheduleId:int}/sessions/{sessionId:int}")]
    [Authorize(Roles = AdminSettings.AdminRole)]
    public Task<IActionResult> DeleteSession(int scheduleId, int sessionId) =>
        Run(async () =>
        {
            await schedules.DeleteSessionAsync(scheduleId, sessionId);
            return NoContent();
        });

    private async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ApiException ex)
        {
            return StatusCode(ex.StatusCode, ex.ToError());
        }
    }
}
