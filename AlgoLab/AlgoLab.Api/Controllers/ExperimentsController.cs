using AlgoLab.Api.Data;
using AlgoLab.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlgoLab.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ExperimentsController : ControllerBase
{
    private readonly AlgoLabDbContext _db;

    public ExperimentsController(
        AlgoLabDbContext db)
    {
        _db = db;
    }


    [HttpGet]
    public async Task<ActionResult<List<Experiment>>>
        GetAll()
    {
        var experiments =
            await _db.Experiments
                .OrderByDescending(
                    e => e.CreatedAt)
                .ToListAsync();

        return Ok(experiments);
    }


    [HttpGet("{id:int}")]
    public async Task<ActionResult<Experiment>>
        GetById(int id)
    {
        var experiment =
            await _db.Experiments
                .Include(e => e.Points)
                .FirstOrDefaultAsync(
                    e => e.Id == id);

        if (experiment is null)
            return NotFound();

        return Ok(experiment);
    }


    [HttpPost]
    public async Task<ActionResult<Experiment>>
        Create(Experiment experiment)
    {
        experiment.AlgorithmSlug = CanonicalSlug(experiment.AlgorithmSlug);
        experiment.Metric = IsPower(experiment.AlgorithmSlug) ? "steps" : experiment.Metric;
        if (experiment.Metric is not ("time-ms" or "steps"))
            return BadRequest("Неизвестная метрика: ожидается time-ms или steps.");
        if (experiment.MaxN < 1 || experiment.Step < 1 || experiment.Runs < 1)
            return BadRequest("Размер, шаг и число запусков должны быть положительными.");
        if (!double.IsFinite(experiment.Mse) || experiment.Mse < 0 ||
            !double.IsFinite(experiment.R2) || !double.IsFinite(experiment.ApproximationCoefficient) ||
            experiment.Points is null ||
            experiment.Points.Any(p => p is null || !double.IsFinite(p.TimeMs) || p.TimeMs < 0 ||
                !double.IsFinite(p.ApproximationTimeMs)))
            return BadRequest("Эксперимент содержит недопустимые значения измерений.");

        experiment.Id = 0;

        experiment.CreatedAt =
            DateTime.UtcNow;

        foreach (var point in experiment.Points)
        {
            point.Id = 0;
        }

        _db.Experiments.Add(
            experiment);

        await _db.SaveChangesAsync();

        return CreatedAtAction(
            nameof(GetById),
            new
            {
                id = experiment.Id
            },
            experiment);
    }


    [HttpDelete("{id:int}")]
    public async Task<IActionResult>
        Delete(int id)
    {
        var experiment =
            await _db.Experiments
                .FirstOrDefaultAsync(
                    e => e.Id == id);

        if (experiment is null)
            return NotFound();

        _db.Experiments.Remove(
            experiment);

        await _db.SaveChangesAsync();

        return NoContent();
    }

    // Поиск эксперимета по алгоритму

    [HttpGet("search")]
    public async Task<ActionResult<Experiment>> Search(
        [FromQuery] string slug,
        [FromQuery] int maxN,
        [FromQuery] int step,
        [FromQuery] int runs,
        [FromQuery] string metric = "time-ms",
        [FromQuery] string? cacheKey = null)
    {
        slug = CanonicalSlug(slug);
        cacheKey ??= "";
        if (IsPower(slug)) metric = "steps";
        if (metric is not ("time-ms" or "steps"))
            return BadRequest("Неизвестная метрика.");
        var experiment = await _db.Experiments
            .Include(e => e.Points)
            .Where(e =>
                e.AlgorithmSlug == slug &&
                e.MaxN == maxN &&
                e.Step == step &&
                e.Runs == runs &&
                e.Metric == metric &&
                e.CacheKey == cacheKey)
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .FirstOrDefaultAsync();

        if (experiment is null)
            return NotFound();

        return Ok(experiment);
    }

    private static string CanonicalSlug(string slug) => slug switch
    {
        "power-simple" => "pow-simple",
        "power-recursive" => "pow-recursive",
        "power-fast" => "pow-fast",
        _ => slug
    };

    private static bool IsPower(string slug) => slug is "pow-simple" or "pow-recursive" or "pow-fast";
}
