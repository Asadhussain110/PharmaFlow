using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Tests;

/// <summary>
/// GS1 parser conformance tests: FNC1 termination, check digits, character sets,
/// lengths, duplicates, unknown AIs, dates, symbology identifiers, HRI input,
/// and the legacy Pakistan profile.
/// </summary>
public sealed class GS1ParserTests
{
    private const string Gs = "\u001D";
    private const string ValidGtin = "08961100972104"; // valid modulo-10 check digit

    private static GS1ParseResult Strict(string input) =>
        GS1Parser.ParseGS1(input, GS1ParsingMode.StrictGs1);

    private static GS1ParseResult Legacy(string input) =>
        GS1Parser.ParseGS1(input, GS1ParsingMode.LegacyPakistanProfile);

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void AssertHasCode(GS1ParseResult result, string code)
        => Assert(result.Diagnostics.Any(d => d.Code == code), $"Expected diagnostic {code}; got: {Describe(result)}");

    private static string Describe(GS1ParseResult result)
        => string.Join("; ", result.Diagnostics.Select(d => $"{d.Severity}:{d.Code}@{d.Offset}"));

    // ── FNC1 / separator handling ──────────────────────────────────────

    public static void Test_Fnc1TerminatesVariableLengthField()
    {
        var r = Strict($"01{ValidGtin}10BATCH01{Gs}212OFYD8D9YE");
        Assert(r.IsValid, Describe(r));
        Assert(r.BatchNumber == "BATCH01", $"Batch truncated: {r.BatchNumber}");
        Assert(r.SerialNumber == "2OFYD8D9YE", $"Serial truncated: {r.SerialNumber}");
        Assert(r.Elements.Single(e => e.Ai == "10").TerminatedBySeparator, "AI 10 separator not recorded");
    }

    public static void Test_AlphabetLedBatchAndSerialArePreserved()
    {
        var r = Strict($"01{ValidGtin}10BATCH01{Gs}212OFYD8D9YE");
        Assert(r.BatchNumber == "BATCH01", "batch starting with letters must not be truncated");
        Assert(r.SerialNumber == "2OFYD8D9YE", "serial starting with digit+letters must not be truncated");
    }

    public static void Test_BatchContainingDigitsThatLookLikeAisIsNotSplit()
    {
        var r = Strict($"01{ValidGtin}10AB1721CD{Gs}2125");
        Assert(r.BatchNumber == "AB1721CD", $"AI lookalikes inside batch split it: {r.BatchNumber}");
        Assert(r.SerialNumber == "25", $"serial wrong: {r.SerialNumber}");
    }

    public static void Test_SeparatorAfterFixedLengthElementIsAccepted()
    {
        var r = Strict($"01{ValidGtin}{Gs}10BATCH01");
        Assert(r.IsValid, Describe(r));
        Assert(r.BatchNumber == "BATCH01", "separator after fixed-length element was not consumed");
    }

    public static void Test_TrailingSeparatorAfterFixedLengthElementIsAccepted()
    {
        var r = Strict($"01{ValidGtin}17270602{Gs}");
        Assert(r.IsValid, Describe(r));
        Assert(r.ExpiryDate == new DateTime(2027, 6, 2), "expiry was not parsed before trailing GS");
    }

    public static void Test_EscapedSeparatorFromTransportIsDecoded()
    {
        var r = Strict($"01{ValidGtin}10BATCH01\\u001D212OFYD8D9YE");
        Assert(r.IsValid, Describe(r));
        Assert(r.BatchNumber == "BATCH01" && r.SerialNumber == "2OFYD8D9YE", "escaped GS was not decoded");
    }

    public static void Test_UnexpectedSeparatorBetweenElementsIsFatal()
    {
        var r = Strict($"01{ValidGtin}{Gs}{Gs}10BATCH01");
        AssertHasCode(r, "UNEXPECTED_SEPARATOR");
        Assert(!r.IsValid, "unexpected separator must invalidate");
    }

    public static void Test_LeadingAndTrailingGroupSeparatorsAreIgnored()
    {
        var r = Strict($"{Gs}01{ValidGtin}{Gs}10BATCH01{Gs}");
        Assert(r.IsValid, Describe(r));
        Assert(r.BatchNumber == "BATCH01", "batch should parse when only leading/trailing separators are present");
    }

    public static void Test_SingleSeparatorDoesNotBecomeUnexpectedSeparatorError()
    {
        var r = Strict($"01{ValidGtin}{Gs}99UNKNOWN");
        AssertHasCode(r, "UNKNOWN_AI");
        Assert(!r.Diagnostics.Any(diagnostic => diagnostic.Code == "UNEXPECTED_SEPARATOR"), Describe(r));
    }

    // ── GTIN validation ────────────────────────────────────────────────

    public static void Test_ValidGtinAccepted() =>
        Assert(Strict($"01{ValidGtin}17270602").IsValid, "valid GTIN rejected");

    public static void Test_InvalidGtinCheckDigitRejected()
    {
        var r = Strict("010896110097210517270602");
        AssertHasCode(r, "INVALID_GTIN_CHECK_DIGIT");
        Assert(!r.IsValid, "bad check digit must invalidate");
    }

    public static void Test_NonNumericGtinRejected() =>
        AssertHasCode(Strict("0108961100972A0417270602"), "INVALID_CHARACTERS");

    public static void Test_TruncatedGtinRejected()
    {
        var r = Strict("010896110097210");
        AssertHasCode(r, "TRUNCATED_ELEMENT");
        Assert(!r.IsValid, "truncated GTIN must invalidate");
    }

    public static void Test_DuplicateGtinRejected()
    {
        var r = Strict($"01{ValidGtin}01{ValidGtin}");
        AssertHasCode(r, "DUPLICATE_AI");
        Assert(!r.IsValid, "duplicate AI 01 must invalidate");
    }

    // ── Unknown AI / strict failure ────────────────────────────────────

    public static void Test_UnknownAiFailsAtOffset()
    {
        var r = Strict("99012345");
        var d = r.Diagnostics.Single(x => x.Code == "UNKNOWN_AI");
        Assert(d.Offset == 0, "offset must point at the unknown AI");
        Assert(!r.IsValid && !r.SyntaxSucceeded, "unknown AI must not produce a valid result");
    }

    public static void Test_NonGs1TextIsNotValid()
    {
        var r = Strict("hello");
        Assert(!r.IsValid, "free text must not be a valid GS1 message");
        Assert(r.ProductName == null, "strict mode must not invent a product name");
    }

    public static void Test_EmptyInputRejected() =>
        AssertHasCode(GS1Parser.ParseGS1("", GS1ParsingMode.StrictGs1), "EMPTY_INPUT");

    public static void Test_OversizedInputDoesNotCrash()
    {
        var r = Strict("01" + new string('1', 100000));
        Assert(!r.IsValid, "oversized garbage must not be valid");
    }

    // ── Dates ──────────────────────────────────────────────────────────

    public static void Test_DayZeroMeansEndOfMonth()
    {
        var r = Strict($"01{ValidGtin}17270200");
        Assert(r.ExpiryDate == new DateTime(2027, 2, 28), $"day 00 -> last day: {r.ExpiryDate}");
        Assert(r.ExpiryDatePrecision == GS1DatePrecision.EndOfMonth, "precision must be EndOfMonth");
    }

    public static void Test_DayPrecisionRetained()
    {
        var r = Strict($"01{ValidGtin}17270602");
        Assert(r.ExpiryDatePrecision == GS1DatePrecision.Day, "day-precision date must keep Day precision");
    }

    public static void Test_MonthZeroRejected() =>
        AssertHasCode(Strict($"01{ValidGtin}17270002"), "INVALID_DATE");

    public static void Test_InvalidDayRejected() =>
        AssertHasCode(Strict($"01{ValidGtin}17270230"), "INVALID_DATE"); // Feb 30

    public static void Test_LeapDayAccepted() =>
        Assert(Strict($"01{ValidGtin}17280229").IsValid, "2028-02-29 must be valid");

    public static void Test_LeapDayRejectedInNonLeapYear() =>
        AssertHasCode(Strict($"01{ValidGtin}17270229"), "INVALID_DATE");

    public static void Test_CenturyResolvesNearReferenceYear()
    {
        // With reference year 2026, yy=99 must resolve to 1999, yy=26 to 2026.
        var opts = new GS1ParseOptions { Mode = GS1ParsingMode.StrictGs1, ReferenceYear = 2026 };
        Assert(GS1Parser.Parse($"01{ValidGtin}17990602", opts).ExpiryDate == new DateTime(1999, 6, 2), "yy=99 -> 1999");
        Assert(GS1Parser.Parse($"01{ValidGtin}17260602", opts).ExpiryDate == new DateTime(2026, 6, 2), "yy=26 -> 2026");
    }

    public static void Test_MissingExpiryStaysNullWithWarning()
    {
        var r = Strict($"01{ValidGtin}10BATCH01");
        Assert(r.ExpiryDate == null, "expiry must never be fabricated");
        AssertHasCode(r, "EXPIRY_ABSENT");
    }

    // ── Other AIs ──────────────────────────────────────────────────────

    public static void Test_SsccAi00Parsed()
    {
        var r = Strict("00006141411234567890");
        Assert(r.Elements.Any(e => e.Ai == "00" && e.RawValue.Length == 18), "AI 00 must parse 18 digits");
    }

    public static void Test_QuantityAi30WithProvenance()
    {
        var r = Strict($"01{ValidGtin}3012");
        Assert(r.Quantity == 12 && r.QuantityAi == "30", $"quantity/provenance: {r.Quantity}/{r.QuantityAi}");
    }

    public static void Test_QuantityAi37WithProvenance()
    {
        var r = Strict($"01{ValidGtin}377");
        Assert(r.Quantity == 7 && r.QuantityAi == "37", $"quantity/provenance: {r.Quantity}/{r.QuantityAi}");
    }

    public static void Test_ConflictingQuantitiesRejected() =>
        AssertHasCode(Strict($"01{ValidGtin}3012{Gs}3713"), "CONFLICTING_QUANTITY");

    public static void Test_NetWeightAi310n()
    {
        var r = Strict($"01{ValidGtin}3102001234");
        Assert(r.NetWeightKilograms == 12.34m, $"net weight: {r.NetWeightKilograms}"); // 3102 => 2 implied decimals
    }

    public static void Test_Ai240IsAdditionalProductIdNotMrp()
    {
        var r = Strict($"01{ValidGtin}240ABC123");
        Assert(r.AdditionalProductId == "ABC123", "AI 240 must be additional product id");
        Assert(r.MRP == null, "AI 240 must never be interpreted as MRP");
        Assert(r.ProductDescriptor == null, "AI 240 must not become a descriptor in strict mode");
    }

    // ── Elements / offsets ─────────────────────────────────────────────

    public static void Test_ElementOffsetsAreRecorded()
    {
        var r = Strict($"01{ValidGtin}17270602");
        var gtin = r.Elements.Single(e => e.Ai == "01");
        var expiry = r.Elements.Single(e => e.Ai == "17");
        Assert(gtin.StartOffset == 0 && gtin.EndOffset == 16, "GTIN offsets");
        Assert(expiry.StartOffset == 16 && expiry.EndOffset == 24, "expiry offsets");
    }

    // ── Symbology identifiers ──────────────────────────────────────────

    public static void Test_SymbologyIdentifierRetained()
    {
        var r = Strict($"]C101{ValidGtin}");
        Assert(r.SymbologyIdentifier == "]C1", "symbology identifier must be retained");
        Assert(r.GTIN == ValidGtin, "payload must parse after identifier");
    }

    public static void Test_NonGs1CarrierWarns() =>
        AssertHasCode(Strict($"]e001{ValidGtin}"), "UNEXPECTED_SYMBOLOGY");

    // ── Parenthesized HRI ──────────────────────────────────────────────

    public static void Test_ParenthesizedHriParses()
    {
        var r = Strict($"(01){ValidGtin}(17)270602(10)BATCH01(21)2OFYD8D9YE");
        Assert(r.IsValid, Describe(r));
        Assert(r.BatchNumber == "BATCH01" && r.SerialNumber == "2OFYD8D9YE", "HRI fields");
    }

    public static void Test_ParenthesizedUnknownAiRejected() =>
        AssertHasCode(Strict($"(01){ValidGtin}(99)XYZ"), "UNKNOWN_AI");

    // ── IsValid semantics ──────────────────────────────────────────────

    public static void Test_MrpAloneIsNotValid()
    {
        var r = Legacy("SomeProduct500mgTabsRs.100.00");
        Assert(!r.IsGs1Message, "proprietary text alone must not be a GS1 message");
    }

    // ── Legacy Pakistan profile ────────────────────────────────────────

    public static void Test_LegacyProfileParsesIssuerSuffix()
    {
        var r = Legacy("0108961100972104101588811125060217270602212OFYD8D9YE240XikaRapid8mgTabs10sRs.320.98");
        Assert(r.GTIN == ValidGtin, $"legacy GTIN: {r.GTIN}");
        Assert(r.ExpiryDate == new DateTime(2027, 6, 2), $"legacy expiry: {r.ExpiryDate}");
        Assert(r.ProductDescriptor == "XikaRapid8mgTabs10sRs.320.98", $"descriptor: {r.ProductDescriptor}");
    }

    public static void Test_LegacyProfileExtractsSuffixFields()
    {
        var r = Legacy("010896400153077010B014117280131240clindacure300mgcap10sRs.343.98");
        Assert(r.GTIN == "08964001530770", $"GTIN: {r.GTIN}");
        Assert(r.Strength == "300mg", $"strength: {r.Strength}");
        Assert(r.DosageForm != null, "dosage form expected");
    }

    public static void Test_LegacyProfileDoesNotFabricateExpiry()
    {
        var r = Legacy("010896110097210410BATCH01240SomeDrug500mgTabs10sRs.100.00");
        Assert(r.ExpiryDate == null, "legacy mode must not fabricate expiry");
    }

    public static void Test_LegacySuffixNormalizesFields()
    {
        var r = Legacy("010896110097210410BATCH01240NUBEROLFORTE500MG/125MGTABS10sMRP:200.00");
        Assert(r.DosageForm == "Tablet", $"dosage form: {r.DosageForm}");
        Assert(r.Strength == "500mg + 125mg", $"strength: {r.Strength}");
        Assert(r.StrengthComponents.Count == 2, $"components: {r.StrengthComponents.Count}");
        Assert(r.Quantity == 10 && r.UnitType == "Strip", "quantity was not normalized");
        Assert(r.MRP == 200.00m, $"MRP: {r.MRP}");
        Assert(r.ProductName == "Nuberol Forte", $"product name: {r.ProductName}");
    }

    public static void Test_BestBeforeFallsBackToExpiry()
    {
        var r = Strict($"01{ValidGtin}15270602");
        Assert(r.BestBeforeDate == new DateTime(2027, 6, 2), "best-before date missing");
        Assert(r.ExpiryDate == r.BestBeforeDate, "best-before date did not populate expiry");
        Assert(!r.Diagnostics.Any(d => d.Code == "EXPIRY_ABSENT"), "fallback still reported missing expiry");
    }

    public static void Test_AlternativeSeparatorsAreDecoded()
    {
        var r = Strict($"]C101{ValidGtin}|10BATCH01|21SERIAL01");
        Assert(r.IsValid, Describe(r));
        Assert(r.BatchNumber == "BATCH01" && r.SerialNumber == "SERIAL01", "alternative separator fields missing");
    }

    public static void Test_AdditionalApplicationIdentifiersAreAccepted()
    {
        var r = Strict($"01{ValidGtin}{Gs}235EXTENSION{Gs}710NHRN");
        Assert(r.IsValid, Describe(r));
        Assert(r.Elements.Any(e => e.Ai == "235") && r.Elements.Any(e => e.Ai == "710"), "new AIs were not parsed");
    }

    public static void Test_ShortHriGtinIsNormalized()
    {
        var r = Strict("(01)4006381333931");
        Assert(r.GTIN == "04006381333931", $"normalized GTIN: {r.GTIN}");
        Assert(r.IsValid, Describe(r));
    }

    public static void Test_SuppliedSamplesDoNotProduceSeparatorErrors()
    {
        string[] samples =
        {
            "01089640002231921728052410C02117",
            "0108961101930424100700551126010117271231240426.00",
            "01089640018259201728011310203731126011321ADZ2OAXUV9240BIOCOBAL 500MCG INJ",
            "01089640028694041728110210C03437",
            "01089640017889281729052210DH0319240NUBEROLFORTETAB.Rs.200.00211788V2T84XQ377Y;",
            "01080026600360491728073110842271XV",
            "010896400182412110JDD05317290300",
            "01089640019855561025H5917270717",
            "01089611015808411728051210DVH0082114EZGOFB13",
            "010896400128202021026700726016041612511729010810002033"
        };

        foreach (string sample in samples)
        {
            var result = GS1Parser.ParseGS1(sample);
            Assert(!result.Diagnostics.Any(diagnostic => diagnostic.Code == "UNEXPECTED_SEPARATOR"),
                $"Sample produced an unexpected separator error: {sample}");
        }
    }

    // ── Descriptor parser (tokenize / classify / assemble) ─────────────────

    private static DescriptorParseResult Descriptor(string text) => DescriptorParser.Parse(text);

    public static void Test_DescriptorSegregatesNameStrengthFormQtyPrice()
    {
        var d = Descriptor("XikaRapid8mgTabs10sRs.320.98");
        Assert(d.ProductName == "Xika Rapid", $"name: {d.ProductName}");
        Assert(d.Strength == "8mg", $"strength: {d.Strength}");
        Assert(d.DosageForm == "Tablet", $"form: {d.DosageForm}");
        Assert(d.Quantity == 10 && d.UnitType == "Strip", $"qty: {d.Quantity}/{d.UnitType}");
        Assert(d.Mrp == 320.98m, $"mrp: {d.Mrp}");
    }

    public static void Test_DescriptorHandlesSpacedFormFirstOrdering()
    {
        var d = Descriptor("BIOCOBAL 500MCG INJ");
        Assert(d.ProductName == "Biocobal", $"name: {d.ProductName}");
        Assert(d.Strength == "500mcg", $"strength: {d.Strength}");
        Assert(d.DosageForm == "Injection", $"form: {d.DosageForm}");
        Assert(d.Confidence == DescriptorConfidence.High, $"confidence: {d.Confidence}");
    }

    public static void Test_TrailingDigitInNameIsNotStolenAsPrice()
    {
        var d = Descriptor("VitaminD3");
        Assert(d.ProductName == "Vitamin D3", $"name: {d.ProductName}");
        Assert(d.Mrp == null, $"mrp must not be fabricated from a name digit: {d.Mrp}");
        Assert(!d.HasStructuredSignal, "an opaque name has no structured signal");
    }

    public static void Test_BareIntegerIsNotAPrice()
    {
        var d = Descriptor("Panadol500mgTabs20");
        Assert(d.Mrp == null, $"a trailing bare integer is not a price: {d.Mrp}");
        Assert(d.Strength == "500mg", $"strength: {d.Strength}");
    }

    public static void Test_BareDecimalIsAPrice()
    {
        var d = Descriptor("426.00");
        Assert(d.Mrp == 426.00m, $"trailing decimal is a price: {d.Mrp}");
    }

    public static void Test_CombinationStrengthProducesTwoComponents()
    {
        var d = Descriptor("Nuberol500mg/125mgTabs");
        Assert(d.StrengthComponents.Count == 2, $"components: {d.StrengthComponents.Count}");
        Assert(d.Strength == "500mg + 125mg", $"strength: {d.Strength}");
        Assert(d.StrengthComponents[0].Value == 500m && d.StrengthComponents[0].Unit == "mg", "first component");
        Assert(d.StrengthComponents[1].Value == 125m, "second component");
    }

    public static void Test_ConcentrationStrengthKeepsPerDenominator()
    {
        var d = Descriptor("Amoxil125mg/5mlSyrup");
        Assert(d.StrengthComponents.Count == 1, $"components: {d.StrengthComponents.Count}");
        Assert(d.Strength == "125mg/5ml", $"strength: {d.Strength}");
        Assert(d.StrengthComponents[0].Per == "5ml", $"per: {d.StrengthComponents[0].Per}");
        Assert(d.DosageForm == "Syrup", $"form: {d.DosageForm}");
    }

    public static void Test_StrengthUnitsAreNormalized()
    {
        Assert(Descriptor("Sandoz2gmInj").Strength == "2g", "gm normalizes to g");
        Assert(Descriptor("Vigantol600iuDrops").Strength == "600IU", "iu normalizes to IU");
        Assert(Descriptor("Pyodine10%w/vSolution").Strength == "10%w/v", "percent w/v retained");
    }

    public static void Test_PackLayoutIsDecomposed()
    {
        var d = Descriptor("Brufen400mg2x10s");
        Assert(d.PackLayout == "2x10", $"layout: {d.PackLayout}");
        Assert(d.StripsPerBox == 2, $"strips/box: {d.StripsPerBox}");
        Assert(d.UnitsPerStrip == 10, $"units/strip: {d.UnitsPerStrip}");
    }

    public static void Test_ReleaseProfileIsSplitFromName()
    {
        var d = Descriptor("DeltacortrilER5mgTabs10s");
        Assert(d.ProductName == "Deltacortril", $"name: {d.ProductName}");
        Assert(d.ReleaseProfile == "ER", $"release: {d.ReleaseProfile}");
        Assert(d.Strength == "5mg", $"strength: {d.Strength}");
    }

    public static void Test_LowConfidenceWhenTokensAreLeftOver()
    {
        var d = Descriptor("Panadol500mgTabs20");
        Assert(d.Confidence != DescriptorConfidence.High, $"confidence: {d.Confidence}");
        Assert(d.ExtractedFields.Count > 0, "extracted fields should be listed for verification");
    }

    public static void Test_StrictModeMinesAi240Descriptor()
    {
        var r = Strict($"01{ValidGtin}{Gs}240XikaRapid8mgTabs10s");
        Assert(r.IsValid, Describe(r));
        Assert(r.AdditionalProductId == "XikaRapid8mgTabs10s", $"apid: {r.AdditionalProductId}");
        Assert(r.ProductName == "Xika Rapid", $"strict name: {r.ProductName}");
        Assert(r.Strength == "8mg", $"strict strength: {r.Strength}");
        Assert(r.DosageForm == "Tablet", $"strict form: {r.DosageForm}");
    }

    public static void Test_StrictOpaqueAi240IsNotMinedAsDescriptor()
    {
        var r = Strict($"01{ValidGtin}240ABC123");
        Assert(r.AdditionalProductId == "ABC123", "opaque code preserved");
        Assert(r.ProductName == null, "opaque code must not become a product name");
        Assert(r.MRP == null, "opaque code must not yield a price");
        Assert(r.ProductDescriptor == null, "opaque code must not become a descriptor");
    }

    public static void Test_LowConfidenceDescriptorRaisesDiagnostic()
    {
        var r = Legacy("010896110097210410BATCH01240SomeDrug500mgTabs20");
        Assert(r.Diagnostics.Any(d => d.Code == "LOW_CONFIDENCE_DESCRIPTOR"),
            "a lower-confidence descriptor extraction must be flagged");
    }
}
