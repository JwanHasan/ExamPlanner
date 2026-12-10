using System.Net.Mail;
using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Auth;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.controller;

// The teachers who can be assigned to exams. The imported files contain no teachers, so planners add them here.
[ApiController]
[Route("api/v1/teachers")]
[Authorize(Roles = ApiRoles.Admin)]
public class TeachersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<TeacherDto>>> GetAll() =>
        await db.Teacher.AsNoTracking()
            .OrderBy(t => t.User.Name)
            .Select(t => new TeacherDto(t.Id, t.User.Name, t.User.Email))
            .ToListAsync();

    // A new teacher gets an account without a password, so it cannot log in. If a teacher account with that
    // email already exists, it is used and its name is left as it is.
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateTeacherRequest request)
    {
        var name = request.Name?.Trim() ?? "";
        var email = request.Email?.Trim().ToLowerInvariant() ?? "";
        if (name.Length is 0 or > 200 || !MailAddress.TryCreate(email, out var address) || address.Address != email)
            return BadRequest(new ApiError(ErrorCodes.InvalidRequest, "Give the teacher a name and a valid email address."));

        var user = await db.User.Include(u => u.Teacher).FirstOrDefaultAsync(u => u.Email.ToLower() == email);
        if (user?.Teacher is not null)
            return Conflict(new ApiError(ErrorCodes.TeacherExists, "There is already a teacher with this email address."));
        if (user is { Role: Role.Student })
            return Conflict(new ApiError(ErrorCodes.TeacherExists, "This email address belongs to a student."));

        var teacher = new Teacher { User = user ?? new User { Name = name, Email = email, Role = Role.Teacher } };
        db.Teacher.Add(teacher);
        await db.SaveChangesAsync();

        return Created($"/api/v1/teachers/{teacher.Id}", new TeacherDto(teacher.Id, teacher.User.Name, teacher.User.Email));
    }
}
