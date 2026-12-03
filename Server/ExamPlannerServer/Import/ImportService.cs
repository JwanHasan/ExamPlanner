namespace ExamPlannerServer.Import;

public class ImportService(
    PlanningElementImporter planningElements,
    StudentRegistrationImporter studentRegistrations
) : IImportService
{
    public async Task<ImportResponse> ImportAsync(IFormFile file)
    {
        await using var stream = file.OpenReadStream();

        var isOpslagsark =
            ImportFileDetector.IsStudentRegistrations(stream);

        return isOpslagsark
            ? await studentRegistrations.ImportAsync(file)
            : await planningElements.ImportAsync(file);
    }
}