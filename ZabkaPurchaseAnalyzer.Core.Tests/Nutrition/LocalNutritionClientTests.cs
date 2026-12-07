namespace ZabkaPurchaseAnalyzer.Core.Tests.Nutrition;

using System.Threading;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using FluentAssertions;

/// <summary>
/// Unit tests for <see cref="LocalNutritionClient"/> upsert behaviour.
/// Covers requirements 6.3, 6.5, 7.1, 7.2, 7.4.
/// </summary>
public class LocalNutritionClientTests : IDisposable
{
    private readonly List<string> _dbPaths = new();

    private string CreateInitializedDatabase()
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"nutr-client-{Guid.NewGuid()}.db");
        _dbPaths.Add(dbPath);

        var connectionString = $"Data Source={dbPath}";
        new DbInitializer().Initialize(connectionString).IsOk.Should().BeTrue();

        return connectionString;
    }

    private static NutritionRecord CreateRecord(
        string productName = "Chleb",
        int energyKcal = 265,
        decimal proteinGrams = 9m,
        decimal fatGrams = 3.2m,
        decimal carbohydratesGrams = 49m,
        decimal saltGrams = 1.5m)
        => new(
            ProductName: productName,
            EnergyKcal: energyKcal,
            ProteinGrams: proteinGrams,
            FatGrams: fatGrams,
            CarbohydratesGrams: carbohydratesGrams,
            SaltGrams: saltGrams);

    public void Dispose()
    {
        foreach (var dbPath in _dbPaths)
        {
            Thread.Sleep(50);
            try
            {
                if (File.Exists(dbPath))
                {
                    File.Delete(dbPath);
                }
            }
            catch (IOException)
            {
                // File still in use, will be cleaned up by the OS
            }
            catch (UnauthorizedAccessException)
            {
                // Access denied, skip deletion
            }
        }
        _dbPaths.Clear();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Constructor_WhenRepositoryIsNull_ShouldThrow()
    {
        var act = () => new LocalNutritionClient(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Upsert_WhenRecordDoesNotExist_ShouldPersistRecord()
    {
        // Arrange
        var connectionString = CreateInitializedDatabase();
        var client = new LocalNutritionClient(new NutritionRepository(connectionString));
        var record = CreateRecord();

        // Act
        var result = client.Upsert(record);

        // Assert
        result.IsOk.Should().BeTrue();

        var getResult = client.Get("Chleb");
        getResult.IsOk.Should().BeTrue();
        getResult.Ok!.ProductName.Should().Be("Chleb");
        getResult.Ok!.EnergyKcal.Should().Be(265);
        getResult.Ok!.ProteinGrams.Should().BeApproximately(9m, 0.001m);
        getResult.Ok!.SaltGrams.Should().BeApproximately(1.5m, 0.001m);
    }

    [Fact]
    public void Upsert_WhenRecordAlreadyExists_ShouldUpdateWithoutDuplicating()
    {
        // Arrange
        var connectionString = CreateInitializedDatabase();
        var client = new LocalNutritionClient(new NutritionRepository(connectionString));

        client.Upsert(CreateRecord()).IsOk.Should().BeTrue();

        var updated = CreateRecord(
            energyKcal: 270,
            proteinGrams: 9.5m,
            fatGrams: 3.0m,
            carbohydratesGrams: 50m,
            saltGrams: 1.3m);

        // Act
        var result = client.Upsert(updated);

        // Assert
        result.IsOk.Should().BeTrue();

        var getResult = client.Get("Chleb");
        getResult.IsOk.Should().BeTrue();
        getResult.Ok!.EnergyKcal.Should().Be(270, "the existing record should be updated");
        getResult.Ok!.ProteinGrams.Should().BeApproximately(9.5m, 0.001m);
        getResult.Ok!.SaltGrams.Should().BeApproximately(1.3m, 0.001m);
    }

    [Fact]
    public void Get_WhenRecordDoesNotExist_ShouldReturnNotFoundError()
    {
        // Arrange
        var connectionString = CreateInitializedDatabase();
        var client = new LocalNutritionClient(new NutritionRepository(connectionString));

        // Act
        var result = client.Get("NonExistentProduct");

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public void Upsert_WhenRepositoryFails_ShouldPropagateError()
    {
        // Arrange
        var client = new LocalNutritionClient(new NutritionRepository(
            "Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db"));

        // Act
        var result = client.Upsert(CreateRecord());

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ValidationError>();
    }
}
