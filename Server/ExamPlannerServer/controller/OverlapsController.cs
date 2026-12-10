using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using ExamPlannerServer.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// Overlap flags for the exam planners. Both calls only read: saving an exam is never refused because of them.
[ApiController]
[Route("api/v1/schedules/{scheduleId:int}/overlaps")]
[Authorize(Roles = ApiRoles.Admin)]
public class OverlapsController(OverlapService overlaps) : ControllerBase
{
    // GET /api/v1/schedules/7/overlaps  -> everything that overlaps in the saved plan
    [HttpGet]
    public Task<IActionResult> Get(int scheduleId) => Run(() => overlaps.GetAsync(scheduleId));

    // POST /api/v1/schedules/7/overlaps/preview  -> what a booking would overlap with, before it is saved
    [HttpPost("preview")]
    public Task<IActionResult> Preview(int scheduleId, [FromBody] OverlapPreviewRequest request) =>
        Run(() => overlaps.PreviewAsync(scheduleId, request));

    private async Task<IActionResult> Run(Func<Task<List<OverlapDto>>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (ApiException ex)
        {
            return StatusCode(ex.StatusCode, ex.ToError());
        }
    }
}
