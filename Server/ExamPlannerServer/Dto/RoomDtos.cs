namespace ExamPlannerServer.Dto;

public record RoomDto(int Id, string Name, int Capacity, int CampusId, string Campus);

public record CampusDto(int Id, string Name, bool IsVirtual);

public class CreateRoomRequest
{
    public string? Name { get; set; }
    public int? Capacity { get; set; }
    public int? CampusId { get; set; }
}
