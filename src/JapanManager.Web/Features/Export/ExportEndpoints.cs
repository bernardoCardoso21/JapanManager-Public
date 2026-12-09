namespace JapanManager.Web.Features.Export;

public static class ExportEndpoints
{
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/export/json", async (ExportService service, CancellationToken cancellationToken) =>
            ToResult(await service.ExportJsonAsync(cancellationToken)));

        endpoints.MapGet(
            "/export/expenses.csv",
            async (DateOnly? from, DateOnly? to, ExportService service, CancellationToken cancellationToken) =>
                from > to
                    ? Results.BadRequest("The start date must not be after the end date.")
                    : ToResult(await service.ExportExpensesCsvAsync(from, to, cancellationToken)));

        return endpoints;
    }

    private static IResult ToResult(ExportFile file) =>
        Results.File(file.Content, file.ContentType, file.FileName);
}
