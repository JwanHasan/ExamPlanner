namespace DatabaseConnection.model;

public class ScheduleReview
{
    public int ScheduleId { get; set; }
    public int TeacherId { get; set; }
    public bool Approved { get; set; }
    public bool Completed { get; set; }
    public string Remarks { get; set; } = "";
    public string? ReviewedVersion { get; set; }

    public Schedule Schedule { get; set; } = null!;
    public Teacher Teacher { get; set; } = null!;
}