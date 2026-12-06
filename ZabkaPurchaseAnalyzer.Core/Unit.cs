namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// A type that represents the absence of a value, used as a placeholder in Result types when no value is returned.
/// </summary>
public readonly struct Unit : IEquatable<Unit>
{
    /// <summary>
    /// The singleton instance of Unit.
    /// </summary>
    public static readonly Unit Default = new();

    /// <summary>
    /// Determines whether two <see cref="Unit"/> instances are equal.
    /// </summary>
    /// <param name="other">An object to compare with this instance.</param>
    /// <returns>true if the instances are equal; otherwise, false.</returns>
    public bool Equals(Unit other) => true;

    /// <summary>
    /// Determines whether two <see cref="Unit"/> instances are equal.
    /// </summary>
    /// <param name="obj">An object to compare with this instance.</param>
    /// <returns>true if the instances are equal; otherwise, false.</returns>
    public override bool Equals(object? obj) => obj is Unit;

    /// <summary>
    /// Returns the hash code for this instance.
    /// </summary>
    /// <returns>A hash code for this instance.</returns>
    public override int GetHashCode() => 0;

    /// <summary>
    /// Returns a string representation of this instance.
    /// </summary>
    /// <returns>A string representation of this instance.</returns>
    public override string ToString() => "()";
}
