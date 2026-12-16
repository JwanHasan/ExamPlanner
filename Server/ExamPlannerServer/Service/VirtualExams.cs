namespace ExamPlannerServer.Service;

// An online exam needs no room. The import cuts "(online)" off the campus name,
// so the activity offering is checked as well as the campus.
public static class VirtualExams
{
    public static bool IsVirtual(bool campusIsVirtual, string activityOffering) =>
        campusIsVirtual
        || activityOffering.Contains("(online)", StringComparison.OrdinalIgnoreCase)
        || activityOffering.Contains("(e-læring)", StringComparison.OrdinalIgnoreCase);
}
