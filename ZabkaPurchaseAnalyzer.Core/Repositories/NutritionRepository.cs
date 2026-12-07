namespace ZabkaPurchaseAnalyzer.Core;

using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Repository implementation for nutrition data access operations using SQLite.
/// </summary>
public sealed class NutritionRepository : INutritionRepository
{
    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="NutritionRepository"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    public NutritionRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);

        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dbPath = Path.GetFullPath(builder.DataSource);
        
        // Ensure directory exists
        try
        {
            var directory = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch (IOException)
        {
            // Directory creation failure will be caught by SQLite on Open()
        }
        catch (UnauthorizedAccessException)
        {
            // Access denied will be caught by SQLite on Open()
        }

        _connectionString = $@"Data Source={dbPath};Mode=ReadWriteCreate;Cache=Shared";
    }

    /// <inheritdoc/>
    public Result<NutritionRecord, NotFoundError> Get(string productName)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT product_name, energy_kcal, protein_grams, fat_grams, 
                       carbohydrates_grams, salt_grams
                FROM nutrition_records
                WHERE product_name = @productName";

            command.Parameters.AddWithValue("@productName", productName);

            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return Result<NutritionRecord, NotFoundError>.Fail(new NotFoundError(
                    Message: $"Nutrition record not found for product: {productName}"
                ));
            }

            var record = new NutritionRecord(
                ProductName: reader["product_name"]!.ToString()!,
                EnergyKcal: Convert.ToInt32(reader["energy_kcal"]!),
                ProteinGrams: Convert.ToDecimal(reader["protein_grams"]!),
                FatGrams: Convert.ToDecimal(reader["fat_grams"]!),
                CarbohydratesGrams: Convert.ToDecimal(reader["carbohydrates_grams"]!),
                SaltGrams: Convert.ToDecimal(reader["salt_grams"]!)
            );

            return Result<NutritionRecord, NotFoundError>.Success(record);
        }
        catch (SqliteException ex)
        {
            return Result<NutritionRecord, NotFoundError>.Fail(new NotFoundError(
                Message: $"SQLite error retrieving nutrition record: {ex.Message}"
            ));
        }
        catch (Exception ex)
        {
            return Result<NutritionRecord, NotFoundError>.Fail(new NotFoundError(
                Message: $"Error retrieving nutrition record: {ex.Message}"
            ));
        }
    }

    /// <inheritdoc/>
    public Result<Unit, ValidationError> Upsert(NutritionRecord record)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO nutrition_records (product_name, energy_kcal, protein_grams, 
                                               fat_grams, carbohydrates_grams, salt_grams)
                VALUES (@productName, @energyKcal, @proteinGrams, @fatGrams, 
                        @carbohydratesGrams, @saltGrams)
                ON CONFLICT(product_name) DO UPDATE SET
                    energy_kcal = excluded.energy_kcal,
                    protein_grams = excluded.protein_grams,
                    fat_grams = excluded.fat_grams,
                    carbohydrates_grams = excluded.carbohydrates_grams,
                    salt_grams = excluded.salt_grams";

            command.Parameters.AddWithValue("@productName", record.ProductName);
            command.Parameters.AddWithValue("@energyKcal", record.EnergyKcal);
            command.Parameters.AddWithValue("@proteinGrams", record.ProteinGrams);
            command.Parameters.AddWithValue("@fatGrams", record.FatGrams);
            command.Parameters.AddWithValue("@carbohydratesGrams", record.CarbohydratesGrams);
            command.Parameters.AddWithValue("@saltGrams", record.SaltGrams);

            command.ExecuteNonQuery();

            return Result<Unit, ValidationError>.Success(Unit.Default);
        }
        catch (SqliteException ex)
        {
            return Result<Unit, ValidationError>.Fail(ValidationErrorFactory.Create($"SQLite error upserting nutrition record: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return Result<Unit, ValidationError>.Fail(ValidationErrorFactory.Create($"Error upserting nutrition record: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<NutritionRecord>, DatabaseError> GetAll()
    {
        try
        {
            var records = new List<NutritionRecord>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT product_name, energy_kcal, protein_grams, fat_grams,
                       carbohydrates_grams, salt_grams
                FROM nutrition_records
                ORDER BY product_name";

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var record = new NutritionRecord(
                    ProductName: reader["product_name"]!.ToString()!,
                    EnergyKcal: Convert.ToInt32(reader["energy_kcal"]!),
                    ProteinGrams: Convert.ToDecimal(reader["protein_grams"]!),
                    FatGrams: Convert.ToDecimal(reader["fat_grams"]!),
                    CarbohydratesGrams: Convert.ToDecimal(reader["carbohydrates_grams"]!),
                    SaltGrams: Convert.ToDecimal(reader["salt_grams"]!)
                );

                records.Add(record);
            }

            return Result<IReadOnlyList<NutritionRecord>, DatabaseError>.Success(records);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<NutritionRecord>, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error retrieving all nutrition records: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }
}
