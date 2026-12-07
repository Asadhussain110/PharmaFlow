using System.Globalization;

namespace PharmaFlow.Wpf.Models
{
    /// <summary>
    /// One active-ingredient strength parsed from a product descriptor.
    /// <see cref="Value"/> + <see cref="Unit"/> is the magnitude (e.g. 500 mg).
    /// <see cref="Per"/> is an optional denominator for concentrations
    /// (e.g. 125 mg "/5ml"); it is null for a plain per-unit strength.
    /// </summary>
    public sealed record StrengthComponent(decimal Value, string Unit, string? Per = null)
    {
        /// <summary>Canonical single-component display, e.g. "500mg" or "125mg/5ml".</summary>
        public string Display => Per is null
            ? $"{FormatValue(Value)}{Unit}"
            : $"{FormatValue(Value)}{Unit}/{Per}";

        private static string FormatValue(decimal value) =>
            value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
