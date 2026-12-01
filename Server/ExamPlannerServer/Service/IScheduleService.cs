using ExamPlannerServer.Dto;

namespace ExamPlannerServer.Service;

public interface IScheduleService
{
    Task<List<ScheduleSummaryDto>> GetAllAsync();
    Task<ScheduleDto?> GetCurrentAsync();
    Task<ScheduleDto?> GetAsync(int scheduleId);
    Task<ScheduleDto> CreateAsync(CreateScheduleRequest request);
    Task<ExamSessionDto> AddSessionAsync(int scheduleId, CreateSessionRequest request);
    Task<ExamSessionDto> UpdateSessionAsync(int scheduleId, int sessionId, UpdateSessionRequest request);
    Task DeleteSessionAsync(int scheduleId, int sessionId);
}
