using DatabaseConnection.model;
using DatabaseConnection.repo;
using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using ExamPlannerServer.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

[ApiController]
[Route("api/v1/courses")]
[Authorize(Roles = ApiRoles.Staff)] // students only see their own information (GET /students/me)
public class CoursesController : ControllerBase
{
    private readonly ICourseRepo _courses;
    private readonly IClassRepo _classes;
    private readonly ICourseService _courseService;

    public CoursesController(
        ICourseRepo courses,
        IClassRepo classes,
        ICourseService courseService
    )
    {
        _courses = courses;
        _classes = classes;
        _courseService = courseService;
    }

    [HttpGet]
    public async Task<ActionResult<List<CourseDto>>> GetCourses()
    {
        var courses = await _courses.GetAllAsync();
        var classCounts = await ClassCountsAsync();

        return courses
            .OrderBy(c => c.Prefix)
            .ThenBy(c => c.SueCode)
            .Select(c => ToDto(
                c,
                classCounts.GetValueOrDefault(c.Id)
            ))
            .ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CourseDto>> GetCourse(int id)
    {
        var course = await _courses.GetCourseByIdAsync(id);

        if (course is null)
        {
            return NotFound(new ApiError(
                ErrorCodes.CourseNotFound,
                $"Course {id} does not exist."
            ));
        }

        return ToDto(
            course,
            await ClassCountAsync(id)
        );
    }

    [HttpPatch("{id:int}")]
    [Authorize(Roles = AdminSettings.AdminRole)]
    public async Task<ActionResult<CourseDto>> UpdateCourse(
        int id,
        [FromBody] UpdateCourseDto dto
    )
    {
        if (string.IsNullOrWhiteSpace(dto.Name) ||
            string.IsNullOrWhiteSpace(dto.SueCode))
        {
            return BadRequest(new ApiError(
                ErrorCodes.InvalidRequest,
                "Name and SueCode must not be empty."
            ));
        }

        var course = await _courses.GetCourseByIdAsync(id);

        if (course is null)
        {
            return NotFound(new ApiError(
                ErrorCodes.CourseNotFound,
                $"Course {id} does not exist."
            ));
        }

        var updated = await _courses.UpdateCourseByIdAsync(
            id,
            dto.SueCode.Trim(),
            course.Prefix,
            dto.Name.Trim(),
            course.Semester,
            course.ECTS,
            course.PriorityTier
        );

        if (updated is null)
        {
            return NotFound(new ApiError(
                ErrorCodes.CourseNotFound,
                $"Course {id} does not exist."
            ));
        }

        return ToDto(
            updated,
            await ClassCountAsync(id)
        );
    }

    // DELETE /api/v1/courses/5  (only the exam planners delete). The course's classes and planning elements,
    // and their enrollments and exams, go with it (database cascade).
    [HttpDelete("{id:int}")]
    [Authorize(Roles = ApiRoles.Admin)]
    public async Task<IActionResult> DeleteCourse(int id)
    {
        if (!await _courses.DeleteAsync(id))
            return NotFound(new ApiError(ErrorCodes.CourseNotFound, $"Course {id} does not exist."));

        return NoContent();
    }

    // POST /api/v1/courses/import  -> only reads the planning-element export and reports
    // how many rows it understood. It saves nothing; the real import is POST /api/v1/imports.
    [HttpPost("import")]
    [Authorize(Roles = ApiRoles.Admin)]
    public async Task<IActionResult> ImportCourses(IFormFile? file)
    [HttpPost("import")]
    public async Task<IActionResult> ImportCourses(
        IFormFile? file
    )
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ApiError(
                ErrorCodes.FileRequired,
                "Choose an Excel file."
            ));
        }

        var result = await _courseService.ImportAsync(file);

        return Ok(result);
    }

    private async Task<Dictionary<int, int>> ClassCountsAsync()
    {
        return (await _classes.GetClassesAsync())
            .GroupBy(c => c.CourseId)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private async Task<int> ClassCountAsync(int courseId)
    {
        return (
            await _classes.GetClassesByCourseIdAsync(courseId)
        ).Count;
    }

    private static CourseDto ToDto(
        Course course,
        int classCount
    )
    {
        return new CourseDto
        {
            Id = course.Id,
            Name = course.Name,
            Semester = course.Semester,
            SueCode = course.SueCode,
            Ects = course.ECTS,
            Notes = null,
            ClassCount = classCount
        };
    }
}