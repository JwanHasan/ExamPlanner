using ExamPlannerServer.Dto;

namespace ExamPlannerServer.Service;

public interface IExamService
{
    Task<List<ExamDto>> GetAllAsync(int? classId, int? priority, string? city);
    Task<ExamDto?> GetAsync(int examId);
}
