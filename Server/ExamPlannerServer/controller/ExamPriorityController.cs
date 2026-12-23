using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using ExamPlannerServer.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// The PO's priority order of the exams. For the planners; it informs and never blocks anything.
[ApiController]
[Route("api/v1/exams")]
[Authorize(Roles = ApiRoles.Admin)]
public class ExamPriorityController(ExamPriorityService priority) : ControllerBase
{
    // GET /api/v1/exams/priority  -> every exam, first to plan first
    [HttpGet("priority")]
    public async Task<ActionResult<List<ExamPriorityDto>>> GetAll(CancellationToken ct) =>
        await priority.GetAsync(ct);

    // PUT /api/v1/exams/{planningElementId}/priority-facts
    [HttpPut("{planningElementId:guid}/priority-facts")]
    public async Task<IActionResult> SetFacts(Guid planningElementId, [FromBody] PriorityFactsRequest request, CancellationToken ct) =>
        await priority.SetFactsAsync(planningElementId, request, ct)
            ? NoContent()
            : NotFound(new ApiError(ErrorCodes.PlanningElementNotFound, $"Planning element {planningElementId} does not exist."));
}
