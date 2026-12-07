using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    public enum GS1ParsingMode
    {
        StrictGs1,
        LegacyPakistanProfile,
        AutoDetect
    }

    public enum GS1DiagnosticSeverity
    {
        Information,
        Warning,
        Error
    }

    public enum GS1DatePrecision
    {
        Day,
        EndOfMonth
    }

    public sealed record GS1Diagnostic(
        GS1DiagnosticSeverity Severity,
        string Code,
        string Message,
        int Offset = -1,
        string? Ai = null,
        string? RawValue = null);

    public sealed record GS1Element(
        string Ai,
        string RawValue,
        int StartOffset,
        int EndOffset,
        bool TerminatedBySeparator);

    public sealed class GS1ParseOptions
    {
        public GS1ParsingMode Mode { get; init; } = GS1ParsingMode.AutoDetect;
        public int ReferenceYear { get; init; } = DateTime.Today.Year;

        /// <summary>When true (default), free-text AI 240 content is mined for
        /// product name, strength, dosage form, pack layout, release profile and
        /// price. Applies to strict GS1 and the legacy Pakistan profile alike.</summary>
        public bool MineDescriptor { get; init; } = true;
    }

    public class GS1ParseResult
    {
        public string? GTIN { get; internal set; }
        public string? AdditionalProductId { get; internal set; }
        public string? ProductDescriptor { get; internal set; }
        public string? ProductName { get; internal set; }
        public string? Strength { get; internal set; }
        public List<StrengthComponent> StrengthComponents { get; } = new();
        public string? DosageForm { get; internal set; }
        public string? ReleaseProfile { get; internal set; }
        public int? UnitsPerStrip { get; internal set; }
        public int? StripsPerBox { get; internal set; }
        public string? PackLayout { get; internal set; }
        public string? BatchNumber { get; internal set; }
        public string? SerialNumber { get; internal set; }
        public DateTime? ManufactureDate { get; internal set; }
        public DateTime? PackagingDate { get; internal set; }
        public DateTime? BestBeforeDate { get; internal set; }
        public DateTime? ExpiryDate { get; internal set; }
        public GS1DatePrecision? ManufactureDatePrecision { get; internal set; }
        public GS1DatePrecision? PackagingDatePrecision { get; internal set; }
        public GS1DatePrecision? BestBeforeDatePrecision { get; internal set; }
        public GS1DatePrecision? ExpiryDatePrecision { get; internal set; }
        public decimal? NetWeightKilograms { get; internal set; }
        public decimal? NetWeightPounds { get; internal set; }
        public decimal? MRP { get; internal set; }
        public int? Quantity { get; internal set; }
        public string? QuantityAi { get; internal set; }
        public string? UnitType { get; internal set; }
        public string RawInput { get; internal set; } = string.Empty;
        public string RawSuffix { get; internal set; } = string.Empty;
        public string? SymbologyIdentifier { get; internal set; }
        public GS1ParsingMode ParsingMode { get; internal set; }
        public DescriptorConfidence? DescriptorConfidence { get; internal set; }
        public List<string> LowConfidenceFields { get; } = new();
        public List<GS1Element> Elements { get; } = new();
        public List<GS1Diagnostic> Diagnostics { get; } = new();
        public List<string> Warnings => Diagnostics
            .Where(d => d.Severity != GS1DiagnosticSeverity.Information)
            .Select(d => d.Message)
            .ToList();
        public bool HasFatalErrors => Diagnostics.Any(d => d.Severity == GS1DiagnosticSeverity.Error);
        public bool SyntaxSucceeded { get; internal set; }
        public bool IsGs1Message => SyntaxSucceeded && Elements.Count > 0;
        public bool IsValid => IsGs1Message && !HasFatalErrors;
    }

    public static class GS1Parser
    {
        private const char GroupSeparator = '\u001d';

        private enum AiDataKind
        {
            Numeric,
            Gs1Text
        }

        private sealed record AiDefinition(
            string Pattern,
            int MinLength,
            int MaxLength,
            bool IsFixedLength,
            AiDataKind DataKind,
            bool AllowMultiple = false);

        private static readonly AiDefinition[] AiDefinitions =
        {
            new("00", 18, 18, true, AiDataKind.Numeric),
            new("01", 14, 14, true, AiDataKind.Numeric),
            new("02", 14, 14, true, AiDataKind.Numeric),
            new("10", 1, 20, false, AiDataKind.Gs1Text),
            new("11", 6, 6, true, AiDataKind.Numeric),
            new("13", 6, 6, true, AiDataKind.Numeric),
            new("15", 6, 6, true, AiDataKind.Numeric),
            new("17", 6, 6, true, AiDataKind.Numeric),
            new("21", 1, 20, false, AiDataKind.Gs1Text),
            new("22", 1, 20, false, AiDataKind.Gs1Text),
            new("30", 1, 8, false, AiDataKind.Numeric),
            new("37", 1, 8, false, AiDataKind.Numeric),
            new("235", 1, 28, false, AiDataKind.Gs1Text),
            new("240", 1, 30, false, AiDataKind.Gs1Text),
            new("241", 1, 30, false, AiDataKind.Gs1Text),
            new("242", 1, 6, false, AiDataKind.Numeric),
            new("250", 1, 30, false, AiDataKind.Gs1Text),
            new("251", 1, 30, false, AiDataKind.Gs1Text),
            new("310n", 6, 6, true, AiDataKind.Numeric),
            new("320n", 6, 6, true, AiDataKind.Numeric),
            new("390n", 1, 15, false, AiDataKind.Numeric),
            new("710", 1, 20, false, AiDataKind.Gs1Text),
            new("711", 1, 20, false, AiDataKind.Gs1Text),
            new("712", 1, 20, false, AiDataKind.Gs1Text),
            new("713", 1, 20, false, AiDataKind.Gs1Text),
            new("714", 1, 20, false, AiDataKind.Gs1Text),
            new("7003", 10, 10, true, AiDataKind.Numeric),
            new("8004", 1, 30, false, AiDataKind.Gs1Text),
            new("8012", 1, 20, false, AiDataKind.Gs1Text),
            new("8013", 1, 25, false, AiDataKind.Gs1Text),
            new("8020", 1, 25, false, AiDataKind.Gs1Text)
        };

        public static GS1ParseResult ParseGS1(string rawScan, GS1ParsingMode mode)
            => Parse(rawScan, new GS1ParseOptions { Mode = mode });

        public static GS1ParseResult ParseGS1(string rawScan)
            => Parse(rawScan, new GS1ParseOptions());

        public static GS1ParseResult Parse(string rawInput, GS1ParseOptions? options = null)
        {
            options ??= new GS1ParseOptions();
            var result = new GS1ParseResult
            {
                RawInput = rawInput ?? string.Empty,
                ParsingMode = options.Mode
            };

            if (string.IsNullOrWhiteSpace(rawInput))
            {
                AddError(result, "EMPTY_INPUT", "GS1 input is empty.");
                return result;
            }

            try
            {
                // Trim transport whitespace, but never trim GS: a trailing GS
                // is a valid FNC1 terminator emitted by some scanners.
                string input = rawInput.Trim(' ', '\t', '\r', '\n');
                input = DecodeEscapedGroupSeparators(input);
                input = ExtractSymbologyIdentifier(result, input);
                input = DecodeAlternativeSeparators(input);
                GS1ParsingMode mode = options.Mode == GS1ParsingMode.AutoDetect
                    ? (input.Contains(GroupSeparator) ? GS1ParsingMode.StrictGs1 : GS1ParsingMode.LegacyPakistanProfile)
                    : options.Mode;
                result.ParsingMode = mode;

                if (mode == GS1ParsingMode.LegacyPakistanProfile)
                    ParseLegacyPakistan(result, input, options.ReferenceYear);
                else if (input.StartsWith("(", StringComparison.Ordinal))
                    ParseParenthesized(result, input, options.ReferenceYear);
                else
                    ParseScannerElementString(result, input, options.ReferenceYear);

                if (mode == GS1ParsingMode.LegacyPakistanProfile)
                {
                    for (int index = 0; index < result.Diagnostics.Count; index++)
                    {
                        if (result.Diagnostics[index].Code != "UNEXPECTED_SEPARATOR")
                            continue;
                        var diagnostic = result.Diagnostics[index];
                        result.Diagnostics[index] = diagnostic with { Severity = GS1DiagnosticSeverity.Warning };
                    }
                }

                if (result.ExpiryDate == null && result.BestBeforeDate != null)
                    result.ExpiryDate = result.BestBeforeDate;

                result.SyntaxSucceeded = result.Elements.Count > 0 && !result.HasFatalErrors;
                ValidateApplicationFields(result);
                if (options.MineDescriptor)
                    MineDescriptor(result);
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            {
                AddError(result, "INVALID_FORMAT", "The GS1 input could not be parsed.");
            }

            return result;
        }

        private static void ParseScannerElementString(GS1ParseResult result, string input, int referenceYear)
        {
            while (input.Length > 0 && input[0] == GroupSeparator)
            {
                input = input.Substring(1);
            }

            while (input.Length > 0 && input[^1] == GroupSeparator)
            {
                input = input.Substring(0, input.Length - 1);
            }

            int cursor = 0;
            while (cursor < input.Length)
            {
                if (input[cursor] == GroupSeparator)
                {
                    if (cursor == 0 || cursor == input.Length - 1)
                    {
                        cursor++;
                        continue;
                    }

                    if (cursor + 1 < input.Length && input[cursor + 1] == GroupSeparator)
                    {
                        AddError(result, "UNEXPECTED_SEPARATOR", "Unexpected group separator between elements.", cursor);
                        return;
                    }

                    if (!TryGetDefinition(input, cursor + 1, out _, out _))
                    {
                        cursor++;
                        continue;
                    }

                    cursor++;
                    continue;
                }

                if (!TryGetDefinition(input, cursor, out string ai, out AiDefinition definition))
                {
                    AddError(result, "UNKNOWN_AI", "No supported GS1 application identifier starts at this offset.", cursor);
                    return;
                }

                int valueStart = cursor + ai.Length;
                int valueEnd;
                bool terminatedBySeparator = false;
                if (definition.IsFixedLength)
                {
                    valueEnd = valueStart + definition.MaxLength;
                    if (valueEnd > input.Length)
                    {
                        int separator = input.IndexOf(GroupSeparator, valueStart);
                        int candidateLength = separator >= 0 ? separator - valueStart : input.Length - valueStart;
                        if ((ai == "01" || ai == "02") && IsShortGtinLength(candidateLength)
                            && separator >= 0
                            && CanNormalizeGtin(input.Substring(valueStart, candidateLength)))
                        {
                            valueEnd = separator >= 0 ? separator : input.Length;
                            terminatedBySeparator = separator >= 0;
                        }
                        else
                        {
                            AddError(result, "TRUNCATED_ELEMENT", $"AI {ai} requires {definition.MaxLength} data characters.", cursor, ai);
                            return;
                        }
                    }
                }
                else
                {
                    int separator = input.IndexOf(GroupSeparator, valueStart);
                    valueEnd = separator >= 0 ? separator : input.Length;
                    terminatedBySeparator = separator >= 0;
                }

                string value = input.Substring(valueStart, valueEnd - valueStart);
                AddElement(result, ai, definition, value, cursor, valueEnd, terminatedBySeparator, referenceYear);
                if (result.HasFatalErrors)
                    return;

                cursor = terminatedBySeparator ? valueEnd + 1 : valueEnd;
                if (!terminatedBySeparator && definition.IsFixedLength && cursor < input.Length
                    && input[cursor] == GroupSeparator)
                {
                    // A separator after a fixed-length field is redundant but
                    // valid FNC1 output. It may also terminate the symbol.
                    if (cursor + 1 >= input.Length)
                    {
                        cursor++;
                        continue;
                    }

                    if (input[cursor + 1] == GroupSeparator)
                    {
                        AddError(result, "UNEXPECTED_SEPARATOR", "Unexpected group separator between elements.", cursor);
                        return;
                    }

                    if (!TryGetDefinition(input, cursor + 1, out _, out _))
                    {
                        cursor++;
                        continue;
                    }

                    cursor++;
                }
            }
        }

        private static void ParseParenthesized(GS1ParseResult result, string input, int referenceYear)
        {
            int cursor = 0;
            while (cursor < input.Length)
            {
                Match aiMatch = Regex.Match(input.Substring(cursor), @"^\((\d{2,4})\)", RegexOptions.CultureInvariant);
                if (!aiMatch.Success)
                {
                    AddError(result, "INVALID_HRI", "Expected a parenthesized application identifier.", cursor);
                    return;
                }

                string ai = aiMatch.Groups[1].Value;
                if (!TryGetDefinition(ai, out AiDefinition definition))
                {
                    AddError(result, "UNKNOWN_AI", $"AI {ai} is not supported.", cursor, ai);
                    return;
                }

                int valueStart = cursor + aiMatch.Length;
                int nextAi = input.IndexOf('(', valueStart);
                int valueEnd = nextAi >= 0 ? nextAi : input.Length;
                string value = input.Substring(valueStart, valueEnd - valueStart);
                AddElement(result, ai, definition, value, cursor, valueEnd, nextAi >= 0, referenceYear);
                if (result.HasFatalErrors)
                    return;
                cursor = valueEnd;
            }
        }

        private static void ParseLegacyPakistan(GS1ParseResult result, string input, int referenceYear)
        {
            if (input.IndexOf(GroupSeparator) >= 0 || input.StartsWith("(", StringComparison.Ordinal))
            {
                if (input.StartsWith("(", StringComparison.Ordinal))
                    ParseParenthesized(result, input, referenceYear);
                else
                    ParseScannerElementString(result, input, referenceYear);
                return;
            }

            AddDiagnostic(result, GS1DiagnosticSeverity.Warning, "LEGACY_PROFILE",
                "Parsed with the explicitly selected legacy Pakistan profile; variable-length boundaries are issuer-specific.");

            int cursor = 0;
            while (cursor < input.Length)
            {
                if (!TryGetDefinition(input, cursor, out string ai, out AiDefinition definition))
                {
                    result.RawSuffix = input.Substring(cursor);
                    return;
                }

                int valueStart = cursor + ai.Length;
                int valueEnd;
                if (definition.IsFixedLength)
                {
                    valueEnd = valueStart + definition.MaxLength;
                    if (valueEnd > input.Length)
                    {
                        AddError(result, "TRUNCATED_ELEMENT", $"AI {ai} requires {definition.MaxLength} data characters.", cursor, ai);
                        return;
                    }
                }
                else if (ai == "240")
                {
                    string descriptor = input.Substring(valueStart);
                    int descriptorLength = Math.Min(descriptor.Length, definition.MaxLength);
                    AddElement(result, ai, definition, descriptor.Substring(0, descriptorLength), cursor,
                        valueStart + descriptorLength, false, referenceYear);
                    result.ProductDescriptor = descriptor;
                    result.RawSuffix = descriptor;
                    return;
                }
                else
                {
                    valueEnd = FindLegacyBoundary(input, valueStart, ai);
                    if (valueEnd < 0)
                    {
                        AddError(result, "AMBIGUOUS_LEGACY_BOUNDARY",
                            $"AI {ai} has no deterministic boundary in this legacy payload.", cursor, ai);
                        return;
                    }
                }

                string value = input.Substring(valueStart, valueEnd - valueStart);
                AddElement(result, ai, definition, value, cursor, valueEnd, false, referenceYear);
                if (result.HasFatalErrors)
                    return;
                cursor = valueEnd;
            }
        }

        private static int FindLegacyBoundary(string input, int valueStart, string currentAi)
        {
            for (int offset = valueStart + 1; offset < input.Length; offset++)
            {
                if (!TryGetDefinition(input, offset, out string candidateAi, out AiDefinition candidate) ||
                    (!candidate.IsFixedLength && candidateAi != "240") ||
                    (candidate.IsFixedLength && offset + candidateAi.Length + candidate.MaxLength > input.Length))
                    continue;

                if (candidateAi == "240")
                    return offset;

                string candidateValue = input.Substring(offset + candidateAi.Length, candidate.MaxLength);
                if (candidate.DataKind == AiDataKind.Numeric && candidateValue.All(IsAsciiDigit) &&
                    (!IsDateAi(candidateAi) || TryParseDate(candidateValue, DateTime.Today.Year, out _, out _)))
                    return offset;
            }

            return input.Length;
        }

        private static void AddElement(GS1ParseResult result, string ai, AiDefinition definition, string value,
            int startOffset, int endOffset, bool terminatedBySeparator, int referenceYear)
        {
            if ((ai == "01" || ai == "02") && CanNormalizeGtin(value))
                value = NormalizeGtin(value);

            ValidateElement(result, ai, definition, value, startOffset);
            if (result.HasFatalErrors)
                return;

            if (!definition.AllowMultiple && result.Elements.Any(e => e.Ai == ai))
            {
                AddError(result, "DUPLICATE_AI", $"AI {ai} must not occur more than once.", startOffset, ai, value);
                return;
            }

            result.Elements.Add(new GS1Element(ai, value, startOffset, endOffset, terminatedBySeparator));
            ProjectElement(result, ai, value, referenceYear, startOffset);
        }

        private static void ValidateElement(GS1ParseResult result, string ai, AiDefinition definition,
            string value, int offset)
        {
            if (value.Length < definition.MinLength || value.Length > definition.MaxLength)
            {
                AddError(result, "INVALID_LENGTH",
                    $"AI {ai} data length must be between {definition.MinLength} and {definition.MaxLength}.",
                    offset, ai, value);
                return;
            }

            bool validCharacters = definition.DataKind == AiDataKind.Numeric
                ? value.All(IsAsciiDigit)
                : value.All(c => c >= 32 && c <= 126 && c != GroupSeparator);
            if (!validCharacters)
                AddError(result, "INVALID_CHARACTERS", $"AI {ai} contains characters outside its GS1 data character set.",
                    offset, ai, value);
        }

        private static void ProjectElement(GS1ParseResult result, string ai, string value, int referenceYear, int offset)
        {
            switch (ai)
            {
                case "01":
                    result.GTIN = NormalizeGtin(value);
                    if (!HasValidMod10CheckDigit(result.GTIN))
                        AddError(result, "INVALID_GTIN_CHECK_DIGIT", "AI 01 contains an invalid GS1 check digit.", offset, ai, value);
                    break;
                case "02":
                    if (result.GTIN == null)
                        result.GTIN = NormalizeGtin(value);
                    if (!HasValidMod10CheckDigit(result.GTIN))
                        AddError(result, "INVALID_GTIN_CHECK_DIGIT", "AI 02 contains an invalid GS1 check digit.", offset, ai, value);
                    break;
                case "10":
                    result.BatchNumber = value;
                    break;
                case "11":
                    SetDate(result, ai, value, referenceYear, offset, (date, precision) =>
                    {
                        result.ManufactureDate = date;
                        result.ManufactureDatePrecision = precision;
                    });
                    break;
                case "13":
                    SetDate(result, ai, value, referenceYear, offset, (date, precision) =>
                    {
                        result.PackagingDate = date;
                        result.PackagingDatePrecision = precision;
                    });
                    break;
                case "15":
                    SetDate(result, ai, value, referenceYear, offset, (date, precision) =>
                    {
                        result.BestBeforeDate = date;
                        result.BestBeforeDatePrecision = precision;
                    });
                    break;
                case "17":
                    SetDate(result, ai, value, referenceYear, offset, (date, precision) =>
                    {
                        result.ExpiryDate = date;
                        result.ExpiryDatePrecision = precision;
                    });
                    break;
                case "21":
                    result.SerialNumber = value;
                    break;
                case "30":
                case "37":
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int quantity))
                    {
                        if (result.Quantity != null && result.Quantity != quantity)
                            AddError(result, "CONFLICTING_QUANTITY", "Quantity AIs contain conflicting values.", offset, ai, value);
                        result.Quantity = quantity;
                        result.QuantityAi = ai;
                    }
                    else
                    {
                        AddError(result, "INVALID_QUANTITY", $"AI {ai} quantity is outside the supported integer range.", offset, ai, value);
                    }
                    break;
                case "240":
                    result.AdditionalProductId = value;
                    break;
                default:
                    if (ai.StartsWith("310", StringComparison.Ordinal))
                        result.NetWeightKilograms = ParseImpliedDecimal(value, ai[3] - '0');
                    else if (ai.StartsWith("320", StringComparison.Ordinal))
                        result.NetWeightPounds = ParseImpliedDecimal(value, ai[3] - '0');
                    else if (ai.StartsWith("390", StringComparison.Ordinal))
                        result.MRP = ParseImpliedDecimal(value, ai[3] - '0');
                    break;
            }
        }

        private static void SetDate(GS1ParseResult result, string ai, string value, int referenceYear, int offset,
            Action<DateTime, GS1DatePrecision> setter)
        {
            if (TryParseDate(value, referenceYear, out DateTime date, out GS1DatePrecision precision))
                setter(date, precision);
            else
                AddError(result, "INVALID_DATE", $"AI {ai} contains an invalid GS1 date.", offset, ai, value);
        }

        private static bool TryParseDate(string value, int referenceYear, out DateTime date, out GS1DatePrecision precision)
        {
            date = default;
            precision = GS1DatePrecision.Day;
            if (value.Length != 6 || !value.All(IsAsciiDigit))
                return false;

            int yy = int.Parse(value.Substring(0, 2), CultureInfo.InvariantCulture);
            int month = int.Parse(value.Substring(2, 2), CultureInfo.InvariantCulture);
            int day = int.Parse(value.Substring(4, 2), CultureInfo.InvariantCulture);
            if (month is < 1 or > 12)
                return false;

            int century = referenceYear / 100 * 100;
            int[] candidates = { century - 100 + yy, century + yy, century + 100 + yy };
            int year = candidates.OrderBy(candidate => Math.Abs(candidate - referenceYear)).ThenBy(candidate => candidate).First();
            if (day == 0)
            {
                day = DateTime.DaysInMonth(year, month);
                precision = GS1DatePrecision.EndOfMonth;
            }

            if (day < 1 || day > DateTime.DaysInMonth(year, month))
                return false;

            date = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);
            return true;
        }

        private static void ValidateApplicationFields(GS1ParseResult result)
        {
            if (!result.Elements.Any(e => e.Ai == "01" || e.Ai == "02"))
                AddDiagnostic(result, GS1DiagnosticSeverity.Warning, "PRODUCT_ID_ABSENT", "No GTIN AI (01 or 02) was present.");
            if (result.ExpiryDate == null)
                AddDiagnostic(result, GS1DiagnosticSeverity.Warning, "EXPIRY_ABSENT", "Expiry date AI 17 was not present.");
        }

        private static void MineDescriptor(GS1ParseResult result)
        {
            string? text = null;
            if (!string.IsNullOrEmpty(result.ProductDescriptor))
                text = result.ProductDescriptor;
            else if (!string.IsNullOrEmpty(result.RawSuffix))
                text = result.RawSuffix;
            else if (!string.IsNullOrEmpty(result.AdditionalProductId))
                text = result.AdditionalProductId;
            if (text == null)
                return;

            DescriptorParseResult descriptor = DescriptorParser.Parse(text);

            // No structured signal ⇒ the text is an opaque manufacturer code, not a
            // human descriptor. Leave AdditionalProductId as-is and extract nothing.
            if (!descriptor.HasStructuredSignal)
                return;

            if (!string.IsNullOrWhiteSpace(descriptor.ProductName))
                result.ProductName = descriptor.ProductName;
            if (descriptor.StrengthComponents.Count > 0)
            {
                result.Strength = descriptor.Strength;
                result.StrengthComponents.Clear();
                result.StrengthComponents.AddRange(descriptor.StrengthComponents);
            }
            if (descriptor.DosageForm != null)
                result.DosageForm = descriptor.DosageForm;
            if (descriptor.ReleaseProfile != null)
                result.ReleaseProfile = descriptor.ReleaseProfile;
            if (descriptor.PackLayout != null)
                result.PackLayout = descriptor.PackLayout;
            if (descriptor.UnitsPerStrip != null)
                result.UnitsPerStrip = descriptor.UnitsPerStrip;
            if (descriptor.StripsPerBox != null)
                result.StripsPerBox = descriptor.StripsPerBox;
            if (descriptor.UnitType != null)
                result.UnitType = descriptor.UnitType;

            // A real GS1 AI always wins over a descriptor guess.
            result.Quantity ??= descriptor.Quantity;
            result.MRP ??= descriptor.Mrp;

            result.DescriptorConfidence = descriptor.Confidence;
            if (descriptor.Confidence != DescriptorConfidence.High)
            {
                result.LowConfidenceFields.AddRange(descriptor.ExtractedFields);
                string fields = descriptor.ExtractedFields.Count > 0
                    ? " Verify: " + string.Join(", ", descriptor.ExtractedFields) + "."
                    : string.Empty;
                AddDiagnostic(result, GS1DiagnosticSeverity.Warning, "LOW_CONFIDENCE_DESCRIPTOR",
                    "Descriptor fields were auto-extracted with lower confidence." + fields);
            }
        }

        private static string ExtractSymbologyIdentifier(GS1ParseResult result, string input)
        {
            if (input.Length < 3 || input[0] != ']')
                return input;

            result.SymbologyIdentifier = input.Substring(0, 3);
            string identifier = result.SymbologyIdentifier;
            if (identifier is not "]C1" and not "]d2")
                AddDiagnostic(result, GS1DiagnosticSeverity.Warning, "UNEXPECTED_SYMBOLOGY",
                    $"Symbology identifier {identifier} does not assert a GS1-128 or GS1 DataMatrix message.");
            return input.Substring(3);
        }

        private static string DecodeEscapedGroupSeparators(string input)
        {
            // A few camera/scanner bridges serialize control characters as
            // literal "\\u001D" or "\\x1D" text. Decode those forms once at
            // the desktop boundary; an actual WebSocket GS remains unchanged.
            return input
                .Replace("\\u001D", GroupSeparator.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("\\x1D", GroupSeparator.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("<GS>", GroupSeparator.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{GS}", GroupSeparator.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("^029", GroupSeparator.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        private static string DecodeAlternativeSeparators(string input)
        {
            foreach (char separator in new[] { '|', '~' })
            {
                string[] fields = input.Split(separator);
                if (fields.Length <= 1 || fields.Any(field => field.Length > 0 && !TryGetDefinition(field, 0, out _, out _)))
                    continue;

                input = string.Join(GroupSeparator, fields);
            }

            return input;
        }

        private static string NormalizeGtin(string value) => value.PadLeft(14, '0');

        private static bool IsShortGtinLength(int length) => length is 8 or 12 or 13;

        private static bool CanNormalizeGtin(string value)
            => IsShortGtinLength(value.Length) && HasValidMod10CheckDigit(NormalizeGtin(value));

        private static bool TryGetDefinition(string input, int offset, out string ai, out AiDefinition definition)
        {
            foreach (int length in new[] { 4, 3, 2 })
            {
                if (offset + length > input.Length)
                    continue;
                string candidate = input.Substring(offset, length);
                if (TryGetDefinition(candidate, out definition))
                {
                    ai = candidate;
                    return true;
                }
            }
            ai = string.Empty;
            definition = null!;
            return false;
        }

        private static bool TryGetDefinition(string ai, out AiDefinition definition)
        {
            definition = AiDefinitions.FirstOrDefault(candidate =>
                candidate.Pattern.EndsWith("n", StringComparison.Ordinal)
                    ? ai.Length == candidate.Pattern.Length &&
                      ai.StartsWith(candidate.Pattern.Substring(0, candidate.Pattern.Length - 1), StringComparison.Ordinal) &&
                      IsAsciiDigit(ai[^1])
                    : ai == candidate.Pattern)!;
            return definition != null;
        }

        private static bool IsDateAi(string ai) => ai is "11" or "13" or "15" or "17";

        private static bool IsAsciiDigit(char value) => value is >= '0' and <= '9';

        private static bool HasValidMod10CheckDigit(string value)
        {
            if (value.Length < 2 || !value.All(IsAsciiDigit))
                return false;
            int sum = 0;
            bool multiplyByThree = true;
            for (int index = value.Length - 2; index >= 0; index--)
            {
                int digit = value[index] - '0';
                sum += digit * (multiplyByThree ? 3 : 1);
                multiplyByThree = !multiplyByThree;
            }
            return (10 - sum % 10) % 10 == value[^1] - '0';
        }

        private static decimal ParseImpliedDecimal(string value, int decimalPlaces)
            => decimal.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture) /
               (decimal)Math.Pow(10, decimalPlaces);

        private static void AddError(GS1ParseResult result, string code, string message, int offset = -1,
            string? ai = null, string? rawValue = null)
            => AddDiagnostic(result, GS1DiagnosticSeverity.Error, code, message, offset, ai, rawValue);

        private static void AddDiagnostic(GS1ParseResult result, GS1DiagnosticSeverity severity, string code,
            string message, int offset = -1, string? ai = null, string? rawValue = null)
            => result.Diagnostics.Add(new GS1Diagnostic(severity, code, message, offset, ai, rawValue));

        public static bool IsGS1Barcode(string rawScan)
            => Parse(rawScan, new GS1ParseOptions()).IsValid;

        /// <summary>Validates a GTIN-14: exactly 14 digits with a correct GS1 modulo-10 check digit.</summary>
        public static bool IsValidGtin(string? value)
            => value is { Length: 14 } && value.All(IsAsciiDigit) && HasValidMod10CheckDigit(value);
    }
}
