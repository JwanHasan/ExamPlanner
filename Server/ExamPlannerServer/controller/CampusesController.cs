using ExamPlannerServer.Auth;
using DatabaseConnection.repo;
using ExamPlannerServer.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExamPlannerServer.controller;

// Campuses, API_CONTRACT.md section 32. The import creates them from the planning-element export.
[ApiController]
[Route("api/v1/campuses")]
[Authorize(Roles = ApiRoles.Staff)] // students only see their own information (GET /students/me)
public class CampusesController(ICampusRepo campuses) : ControllerBase
{
    // GET /api/v1/campuses  (32.1)
    [HttpGet]
    public async Task<ActionResult<List<CampusDto>>> GetAll() =>
        (await campuses.GetAllAsync())
            .OrderBy(c => c.Name)
            .Select(c => new CampusDto(c.Id, c.Name, c.IsVirtual))
            .ToList();
}
