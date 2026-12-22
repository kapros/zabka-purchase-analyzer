namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// A single structured fact stored in agent memory.
/// </summary>
/// <param name="FactKey">The fact identifier (e.g. "dietary_restriction", "favorite_product").</param>
/// <param name="FactValue">The fact value (e.g. "vegetarian", "whole grain bread").</param>
/// <param name="Confidence">Extraction confidence between 0.0 and 1.0.</param>
/// <param name="SourceTurn">The turn index where the fact was observed.</param>
/// <param name="UpdatedAt">When the fact was last updated (UTC).</param>
public readonly record struct FactEntry(string FactKey, string FactValue, double Confidence, int SourceTurn, DateTimeOffset UpdatedAt);