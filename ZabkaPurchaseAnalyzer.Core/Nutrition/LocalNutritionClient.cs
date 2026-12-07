namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Nutrition client backed by the local SQLite cache.
/// </summary>
/// <remarks>
/// MVP scope: all reads and writes are served directly from the local repository,
/// with no remote endpoint fallback. Remote support may be added later.
/// </remarks>
public sealed class LocalNutritionClient : INutritionClient
{
    private readonly INutritionRepository _repository;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalNutritionClient"/> class.
    /// </summary>
    /// <param name="repository">The local nutrition repository used as the cache.</param>
    public LocalNutritionClient(INutritionRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        _repository = repository;
    }

    /// <inheritdoc/>
    public Result<NutritionRecord, NotFoundError> Get(string productName)
        => _repository.Get(productName);

    /// <inheritdoc/>
    public Result<Unit, ValidationError> Upsert(NutritionRecord record)
        => _repository.Upsert(record);
}
