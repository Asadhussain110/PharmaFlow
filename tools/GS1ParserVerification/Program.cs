using PharmaFlow.Wpf.Services;

// GS1 parser verification: conformance checks for GTIN, dates, batch, serial,
// separators, and diagnostics. Exits non-zero on the first failure.

const string Gs = "\u001D";

int failures = 0;
void Check(bool condition, string name, string detail = "")
{
    if (condition)
    {
        Console.WriteLine($"PASS: {name}");
    }
    else
    {
        Console.WriteLine($"FAIL: {name} {detail}");
        failures++;
    }
}

// 1. Strict scanner element string with FNC1 separators.
var strict = GS1Parser.ParseGS1(
    $"01089611009721041727060210BATCH01{Gs}212OFYD8D9YE",
    GS1ParsingMode.StrictGs1);
Check(strict.IsValid, "strict message is valid");
Check(strict.GTIN == "08961100972104", "GTIN extracted", strict.GTIN ?? "null");
Check(strict.BatchNumber == "BATCH01", "full batch preserved", strict.BatchNumber ?? "null");
Check(strict.SerialNumber == "2OFYD8D9YE", "full serial preserved", strict.SerialNumber ?? "null");
Check(strict.ExpiryDate == new DateTime(2027, 6, 2), "expiry date parsed", strict.ExpiryDate?.ToString("o") ?? "null");
Check(strict.Elements.Any(e => e.TerminatedBySeparator), "separator recorded on element");

// 2. Alphabet-led batches and serials must not be truncated.
var alpha = GS1Parser.ParseGS1("010896110097210410BATCH01", GS1ParsingMode.StrictGs1);
Check(alpha.BatchNumber == "BATCH01", "terminal batch keeps letters", alpha.BatchNumber ?? "null");

// 3. Invalid GTIN check digit is a fatal error.
var badGtin = GS1Parser.ParseGS1("010896110097210517270602", GS1ParsingMode.StrictGs1);
Check(!badGtin.IsValid && badGtin.Diagnostics.Any(d => d.Code == "INVALID_GTIN_CHECK_DIGIT"),
    "bad GTIN check digit rejected");

// 4. Unknown AI fails deterministically instead of skipping digits.
var unknown = GS1Parser.ParseGS1("99012345", GS1ParsingMode.StrictGs1);
Check(!unknown.IsValid && unknown.Diagnostics.Any(d => d.Code == "UNKNOWN_AI" && d.Offset == 0),
    "unknown AI reported with offset");

// 5. Missing expiry stays null (never fabricated) and is a diagnostic.
Check(strict.ExpiryDate.HasValue, "baseline: strict message has expiry");
var noExpiry = GS1Parser.ParseGS1("010896110097210410BATCH01", GS1ParsingMode.StrictGs1);
Check(noExpiry.ExpiryDate == null && noExpiry.Diagnostics.Any(d => d.Code == "EXPIRY_ABSENT"),
    "absent expiry is null with diagnostic");

// 6. Month 00 rejected; day 00 means end of month.
var month00 = GS1Parser.ParseGS1("010896110097210417270002", GS1ParsingMode.StrictGs1);
Check(month00.Diagnostics.Any(d => d.Code == "INVALID_DATE"), "month 00 rejected");
var day00 = GS1Parser.ParseGS1("010896110097210417270200", GS1ParsingMode.StrictGs1);
Check(day00.ExpiryDate == new DateTime(2027, 2, 28) &&
      day00.ExpiryDatePrecision == GS1DatePrecision.EndOfMonth, "day 00 = end of month");

// 7. Legacy Pakistan profile: issuer suffix after AI 240.
var legacy = GS1Parser.ParseGS1(
    "0108961100972104101588811125060217270602212OFYD8D9YE240XikaRapid8mgTabs10sRs.320.98",
    GS1ParsingMode.LegacyPakistanProfile);
Check(legacy.GTIN == "08961100972104", "legacy GTIN", legacy.GTIN ?? "null");
Check(legacy.ExpiryDate == new DateTime(2027, 6, 2), "legacy expiry", legacy.ExpiryDate?.ToString("o") ?? "null");
Check(legacy.ProductDescriptor == "XikaRapid8mgTabs10sRs.320.98", "legacy descriptor",
    legacy.ProductDescriptor ?? "null");

if (failures > 0)
{
    Console.WriteLine($"{failures} verification check(s) failed.");
    Environment.Exit(1);
}
Console.WriteLine("All verification checks passed.");
