using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Export;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// The anonymized export of an exam plan, API_CONTRACT.md section 20.
[ApiController]
[Route("api/v1/schedules/{scheduleId:int}/export")]
[Authorize(Roles = ApiRoles.Admin)]
public class ScheduleExportController(ScheduleExportService export, ILogger<ScheduleExportController> logger) : ControllerBase
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // GET /api/v1/schedules/7/export?format=xlsx
    [HttpGet]
    public async Task<IActionResult> Get(int scheduleId, CancellationToken ct, [FromQuery] string format = "xlsx")
    {
        if (!format.Equals("xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ApiError(ErrorCodes.InvalidRequest, "An exam plan can only be exported as xlsx."));

        try
        {
            var file = await export.ExportAsync(scheduleId, ct);
            return File(file.Content, Xlsx, file.FileName);
        }
        catch (ApiException ex)
        {
            return StatusCode(ex.StatusCode, ex.ToError());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Export of exam plan {ScheduleId} failed", scheduleId);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new ApiError(ErrorCodes.ExportFailed, "The exam plan could not be exported."));
        }
    }
}
