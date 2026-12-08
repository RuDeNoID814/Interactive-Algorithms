using AlgoLab.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace AlgoLab.Api.Controllers;

[ApiController]
[Route("api/lab4/external-sort")]
public sealed class ExternalSortController(ExternalSortService sortService) : ControllerBase
{
    [HttpPost("run")]
    [RequestSizeLimit(26 * 1024 * 1024)]
    public async Task<ActionResult<ExternalSortSummary>> Run(
        [FromForm] IFormFile file,
        [FromForm] string method,
        [FromForm] int columnIndex,
        [FromForm] bool numeric,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0) return BadRequest("Загрузи CSV-файл с заголовком.");
        if (file.Length > 25 * 1024 * 1024) return BadRequest("Максимальный размер файла — 25 МБ.");
        try
        {
            await using var stream = file.OpenReadStream();
            var result = await sortService.SortAsync(stream, method, columnIndex, numeric, file.FileName, cancellationToken);
            return Ok(result);
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("download/{id}")]
    public IActionResult Download(string id)
    {
        if (!sortService.TryGetResult(id, out var path, out var name)) return NotFound("Результат не найден или срок хранения истёк.");
        return PhysicalFile(path, "text/csv; charset=utf-8", name);
    }
    [HttpGet("log/{id}")]
    public IActionResult DownloadLog(string id)
    {
        if (!sortService.TryGetLog(id, out var path)) return NotFound("Лог не найден или срок хранения истёк.");
        return PhysicalFile(path, "text/plain; charset=utf-8", "sorting-log.txt");
    }

}
