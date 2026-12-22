using FluentAssertions;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Nutrition;

public class TesseractOcrServiceTests
{
    [Fact]
    public async Task ExtractNutritionAsync_NoDataPathConfigured_ReturnsOcrError()
    {
        var service = new TesseractOcrService(new TesseractOcrOptions { DataPath = null! });

        var result = await service.ExtractNutritionAsync(new MemoryStream(new byte[] { 1 }));

        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<OcrError>();
        result.Error.Description.Should().Contain("data path");
    }

    [Fact]
    public async Task ExtractNutritionAsync_EmptyImageStream_ReturnsOcrError()
    {
        var service = new TesseractOcrService(new TesseractOcrOptions { DataPath = null! });

        var result = await service.ExtractNutritionAsync(new MemoryStream());

        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<OcrError>();
    }
}
