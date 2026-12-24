namespace DynamoNTS.Data
{
    /// <summary>
    /// Filter comparison operators supported by <see cref="NtsLayer.Where"/>.
    /// </summary>
    public enum NtsFilterOperator
    {
        /// <summary>Cell value equals the target value (typed, invariant, numeric tolerance 1e-9).</summary>
        Equal,

        /// <summary>Cell value does not equal the target value.</summary>
        NotEqual,

        /// <summary>Cell value is strictly greater than the target value.</summary>
        GreaterThan,

        /// <summary>Cell value is greater than or equal to the target value.</summary>
        GreaterOrEqual,

        /// <summary>Cell value is strictly less than the target value.</summary>
        LessThan,

        /// <summary>Cell value is less than or equal to the target value.</summary>
        LessOrEqual,

        /// <summary>Cell value matches any element in the target list.</summary>
        In,

        /// <summary>Cell value text contains the target substring (case-insensitive).</summary>
        Contains,

        /// <summary>Cell value text starts with the target prefix (case-insensitive).</summary>
        StartsWith,

        /// <summary>Cell value is null (ignores the target value).</summary>
        IsNull,

        /// <summary>Cell value lies inclusively between two comparable values [min, max].</summary>
        Between
    }
}
