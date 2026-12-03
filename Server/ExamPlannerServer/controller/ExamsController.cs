using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using ExamPlannerServer.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// Exams available for planning, API_CONTRACT.md section 9.
[ApiController]
[Route("api/v1/exams")]
[Authorize(Roles = ApiRoles.Staff)] // students only see their own information (GET /students/me)
public class ExamsController(IExamService exams) : ControllerBase
{
    // GET /api/v1/exams?classId=&priority=&city=  (9.1)
    [HttpGet]
    public async Task<ActionResult<List<ExamDto>>> GetAll(
        [FromQuery] int? classId, [FromQuery] int? priority, [FromQuery] string? city) =>
        await exams.GetAllAsync(classId, priority, city);

    // GET /api/v1/exams/42  (9.2)
    [HttpGet("{examId:int}")]
    public async Task<IActionResult> Get(int examId)
    {
        var exam = await exams.GetAsync(examId);
        return exam is null
            ? NotFound(new ApiError(ErrorCodes.ExamNotFound, $"Exam {examId} does not exist."))
            : Ok(exam);
    }
}
