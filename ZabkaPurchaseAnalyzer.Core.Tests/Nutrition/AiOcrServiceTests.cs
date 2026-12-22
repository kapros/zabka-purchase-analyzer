using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using FluentAssertions;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Nutrition;

public class AiOcrServiceTests
{
    private sealed class FakeChatClient : IChatClient
    {
        private readonly ChatResponse _response;
        public FakeChatClient(ChatResponse response) => _response = response;

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(_response);

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            yield break;
        }

        public object? GetService(Type serviceType, object? key = null) => null;

        public void Dispose() { }
    }

    private static AiOcrService ServiceWithResponse(string assistantText)
    {
        var response = new ChatResponse(new List<ChatMessage>
        {
            new ChatMessage(ChatRole.Assistant, assistantText)
        });
        return new AiOcrService(new FakeChatClient(response), new AiOcrOptions());
    }

    [Fact]
    public async Task ExtractNutritionAsync_ValidJsonResponse_ReturnsRecord()
    {
        var service = ServiceWithResponse("""
            {
              "productName": "Whole grain bread",
              "energyKcal": 265,
              "proteinGrams": 9,
              "fatGrams": 3.2,
              "carbohydratesGrams": 49,
              "saltGrams": 1.5
            }
            """);

        var result = await service.ExtractNutritionAsync(new MemoryStream(new byte[] { 1, 2, 3 }));

        result.IsOk.Should().BeTrue();
        result.Ok!.ProductName.Should().Be("Whole grain bread");
        result.Ok!.EnergyKcal.Should().Be(265);
        result.Ok!.ProteinGrams.Should().BeApproximately(9m, 0.001m);
        result.Ok!.FatGrams.Should().BeApproximately(3.2m, 0.001m);
        result.Ok!.CarbohydratesGrams.Should().BeApproximately(49m, 0.001m);
        result.Ok!.SaltGrams.Should().BeApproximately(1.5m, 0.001m);
    }

    [Fact]
    public async Task ExtractNutritionAsync_MarkdownFencedJson_ReturnsRecord()
    {
        var service = ServiceWithResponse("""
            ```json
            {
              "energyKcal": 200,
              "proteinGrams": 5
            }
            ```
            """);

        var result = await service.ExtractNutritionAsync(new MemoryStream(new byte[] { 1 }));

        result.IsOk.Should().BeTrue();
        result.Ok!.EnergyKcal.Should().Be(200);
        result.Ok!.ProteinGrams.Should().BeApproximately(5m, 0.001m);
    }

    [Fact]
    public async Task ExtractNutritionAsync_EmptyResponse_ReturnsOcrError()
    {
        var service = ServiceWithResponse("");

        var result = await service.ExtractNutritionAsync(new MemoryStream(new byte[] { 1 }));

        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<OcrError>();
        result.Error.Description.Should().Contain("empty");
    }

    [Fact]
    public async Task ExtractNutritionAsync_NoNutritionData_ReturnsOcrError()
    {
        var service = ServiceWithResponse("Sorry, I could not read this image.");

        var result = await service.ExtractNutritionAsync(new MemoryStream(new byte[] { 1 }));

        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<OcrError>();
    }

    [Fact]
    public async Task ExtractNutritionAsync_InvalidJson_ReturnsOcrError()
    {
        var service = ServiceWithResponse("not json at all {{{");

        var result = await service.ExtractNutritionAsync(new MemoryStream(new byte[] { 1 }));

        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<OcrError>();
    }
}
