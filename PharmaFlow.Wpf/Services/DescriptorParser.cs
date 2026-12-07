using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>Confidence in a heuristic descriptor extraction.</summary>
    public enum DescriptorConfidence
    {
        High,
        Medium,
        Low
    }

    /// <summary>Structured fields recovered from a free-text product descriptor
    /// (the free text pharmaceutical manufacturers stuff into GS1 AI 240).</summary>
    public sealed class DescriptorParseResult
    {
        public string? ProductName { get; internal set; }
        public string? Strength { get; internal set; }
        public List<StrengthComponent> StrengthComponents { get; } = new();
        public string? DosageForm { get; internal set; }
        public string? ReleaseProfile { get; internal set; }
        public int? Quantity { get; internal set; }
        public string? UnitType { get; internal set; }
        public int? UnitsPerStrip { get; internal set; }
        public int? StripsPerBox { get; internal set; }
        public string? PackLayout { get; internal set; }
        public decimal? Mrp { get; internal set; }
        public DescriptorConfidence Confidence { get; internal set; } = DescriptorConfidence.Low;

        /// <summary>Tokens that could not be classified — surfaced for auditing.</summary>
        public List<string> UnclassifiedTokens { get; } = new();

        /// <summary>True when at least one structured signal (strength, form,
        /// quantity, pack, price, release) was recognised. When false the text is
        /// treated as an opaque product code rather than a descriptor.</summary>
        public bool HasStructuredSignal { get; internal set; }

        /// <summary>Human-readable names of the fields that were populated, for a
        /// "please verify" prompt when confidence is not High.</summary>
        public List<string> ExtractedFields { get; } = new();
    }

    /// <summary>
    /// Turns a concatenated pharmaceutical descriptor such as
    /// <c>NUBEROLFORTE500MG/125MGTABS10sMRP:200.00</c> into structured fields.
    ///
    /// The pipeline is tokenise → classify → assemble: the text is scanned into
    /// typed tokens (price, pack, strength, quantity, number, word), words are
    /// reclassified into dosage forms / release markers / name, then the leftover
    /// leading words become the product name. Because each token is classified on
    /// its own merits the field order is not fixed, which is the main robustness
    /// win over a positional right-to-left peel.
    /// </summary>
    public static class DescriptorParser
    {
        private enum TokenKind { Word, Number, Strength, Quantity, Pack, Price, Form, Release }

        private sealed class Token
        {
            public TokenKind Kind { get; set; }
            public string Raw { get; set; } = string.Empty;
            public decimal Number { get; set; }
            public bool HasDecimal { get; set; }
            public List<StrengthComponent> Components { get; } = new();
            public int Quantity { get; set; }
            public string? UnitType { get; set; }
            public int? UnitsPerStrip { get; set; }
            public int? StripsPerBox { get; set; }
            public string? PackLayout { get; set; }
            public string? Canonical { get; set; }
        }

        // Units that express a strength magnitude. Longer/more specific first so the
        // alternation does not stop early (e.g. "mmol" before "mg", "gms" before "g").
        private const string UnitPattern =
            @"(?:mmol|meq|mcg|miu|mg|ml|gms|gm|cfu|kg|ng|µg|ug|iu|units|unit|g|l|%(?:w/v|v/v)?)";

        // Denominators that make a strength a concentration (125mg "/5ml").
        private const string PerUnitPattern =
            @"(?:actuation|sachet|spray|dose|puff|drop|tab|cap|ml|l)";

        private static readonly Regex PriceToken = new(
            @"\G(?:Rs\.?|PKR|MRP|M\.R\.P\.?|Price)\s*:?\s*(\d{1,6}(?:\.\d{1,2})?)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex PackToken = new(
            @"\G(\d+)\s*[x×*]\s*(\d+)\s*(?:strips?|tabs?|caps?|s)?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex StrengthAtom = new(
            @"\G(\d+(?:\.\d+)?)\s*(" + UnitPattern + @")(?:\s*/\s*(\d*)\s*(" + PerUnitPattern + @"))?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex StrengthSeparator = new(
            @"\G\s*[/+&]\s*",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // Longer units first so "10strips" is not truncated to "10s"; bare "s"
        // (strips) is last. No trailing lookahead: "10s" is routinely glued to the
        // next field ("10sRs.320.98", "10sMRP:200.00"). "tabs"/"caps" are treated
        // as dosage forms, not counts, so they are deliberately excluded here.
        private static readonly Regex QuantityToken = new(
            @"\G(\d+)\s*(strips?|sachets?|bottles?|vials?|packs?|pcs?|ampoules?|amps?|s)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex NumberToken = new(
            @"\G\d+(?:\.\d+)?",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // Modified-release markers pulled out of the name into their own field.
        private static readonly HashSet<string> ReleaseMarkers = new(StringComparer.OrdinalIgnoreCase)
        {
            "SR", "XR", "XL", "ER", "CR", "LA", "MR", "CD", "PR", "SA"
        };

        // Brand suffixes that stay part of the name but are split off when glued.
        private static readonly string[] NameSuffixes =
        {
            "FORTE", "PLUS", "MAX", "EXTRA", "ULTRA", "JUNIOR", "GOLD", "DUO"
        };

        private static readonly Regex NameSuffixSplit = new(
            @"(?<=[A-Za-z])(" + string.Join("|", NameSuffixes) + @")(?![A-Za-z])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex ReleaseSuffixSplit = new(
            @"(?<=[A-Za-z]{3})(" + string.Join("|", ReleaseMarkers) + @")(?![A-Za-z])",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex CamelCaseSplit = new(
            @"(?<=[a-z])(?=[A-Z])",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // Concatenated (space-stripped) dosage-form spellings mapped to a canonical form.
        private static readonly Dictionary<string, string> FormMap = new(StringComparer.OrdinalIgnoreCase)
        {
            { "TABLETS", "Tablet" }, { "TABLET", "Tablet" }, { "TABS", "Tablet" },
            { "TAB", "Tablet" }, { "TB", "Tablet" },
            { "CAPSULES", "Capsule" }, { "CAPSULE", "Capsule" }, { "CAPS", "Capsule" },
            { "CAP", "Capsule" }, { "CP", "Capsule" },
            { "INJECTIONS", "Injection" }, { "INJECTION", "Injection" },
            { "INJ", "Injection" }, { "VIAL", "Injection" }, { "AMP", "Injection" },
            { "AMPOULE", "Injection" }, { "AMPULE", "Injection" },
            { "SYRUP", "Syrup" }, { "SYR", "Syrup" }, { "ELIXIR", "Syrup" },
            { "SUSPENSION", "Suspension" }, { "SUSP", "Suspension" }, { "SUSPY", "Suspension" },
            { "DROPS", "Drops" }, { "DROP", "Drops" }, { "EYEDROPS", "Eye Drops" },
            { "EARDROPS", "Ear Drops" }, { "NASALDROPS", "Nasal Drops" },
            { "CREAM", "Cream" }, { "OINTMENT", "Ointment" }, { "OINT", "Ointment" },
            { "LOTION", "Lotion" }, { "GEL", "Gel" }, { "FOAM", "Foam" },
            { "PASTE", "Paste" }, { "POWDER", "Powder" }, { "POWD", "Powder" },
            { "DUSTINGPOWDER", "Powder" },
            { "SACHETS", "Sachet" }, { "SACHET", "Sachet" }, { "SACH", "Sachet" },
            { "GRANULES", "Granules" }, { "GRAN", "Granules" },
            { "INHALER", "Inhaler" }, { "INH", "Inhaler" }, { "MDI", "Inhaler" },
            { "ROTACAP", "Inhaler" }, { "ROTAHALER", "Inhaler" },
            { "PATCH", "Patch" }, { "SPRAY", "Spray" }, { "NASALSPRAY", "Nasal Spray" },
            { "SUPPOSITORY", "Suppository" }, { "SUPP", "Suppository" },
            { "PESSARY", "Pessary" }, { "ENEMA", "Enema" },
            { "SOLUTION", "Solution" }, { "SOLN", "Solution" }, { "SOL", "Solution" },
            { "INFUSION", "Infusion" }, { "INF", "Infusion" },
            { "LOZENGE", "Lozenge" }, { "LOZ", "Lozenge" },
            { "CHEWABLE", "Chewable Tablet" }, { "CHEWTAB", "Chewable Tablet" },
            { "DISPERSIBLE", "Dispersible Tablet" }, { "DISPTAB", "Dispersible Tablet" },
            { "EFFERVESCENT", "Effervescent Tablet" }, { "EFFTAB", "Effervescent Tablet" },
            { "SOFTGEL", "Soft Gel Capsule" },
            { "SYRUPPOWDER", "Dry Syrup" }, { "DRYSYRUP", "Dry Syrup" }, { "DS", "Dry Syrup" }
        };

        // Canonical strength-unit spellings.
        private static readonly Dictionary<string, string> UnitCanonical = new(StringComparer.OrdinalIgnoreCase)
        {
            { "mg", "mg" }, { "mcg", "mcg" }, { "µg", "mcg" }, { "ug", "mcg" },
            { "gm", "g" }, { "gms", "g" }, { "g", "g" }, { "kg", "kg" }, { "ng", "ng" },
            { "ml", "ml" }, { "l", "l" },
            { "iu", "IU" }, { "miu", "MIU" }, { "meq", "mEq" }, { "mmol", "mmol" },
            { "cfu", "CFU" }, { "units", "units" }, { "unit", "units" },
            { "%", "%" }, { "%w/v", "%w/v" }, { "%v/v", "%v/v" }
        };

        public static DescriptorParseResult Parse(string? descriptor)
        {
            var result = new DescriptorParseResult();
            if (string.IsNullOrWhiteSpace(descriptor))
                return result;

            var tokens = Lex(descriptor.Trim());
            ReclassifyWords(tokens);
            Assemble(descriptor, tokens, result);
            return result;
        }

        // ── Lexer ──────────────────────────────────────────────────────────

        private static List<Token> Lex(string s)
        {
            var tokens = new List<Token>();
            int i = 0, n = s.Length;
            while (i < n)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c) || c is ',' or ';')
                {
                    i++;
                    continue;
                }

                Match? price = MatchAt(PriceToken, s, i);
                if (price != null)
                {
                    tokens.Add(new Token
                    {
                        Kind = TokenKind.Price,
                        Raw = price.Value,
                        Number = ParseDecimal(price.Groups[1].Value),
                        HasDecimal = true
                    });
                    i += price.Length;
                    continue;
                }

                if (char.IsDigit(c))
                {
                    Match? pack = MatchAt(PackToken, s, i);
                    if (pack != null)
                    {
                        int strips = int.Parse(pack.Groups[1].Value, CultureInfo.InvariantCulture);
                        int perStrip = int.Parse(pack.Groups[2].Value, CultureInfo.InvariantCulture);
                        tokens.Add(new Token
                        {
                            Kind = TokenKind.Pack,
                            Raw = pack.Value,
                            StripsPerBox = strips,
                            UnitsPerStrip = perStrip,
                            PackLayout = $"{strips}x{perStrip}",
                            UnitType = "Box"
                        });
                        i += pack.Length;
                        continue;
                    }

                    if (TryLexStrength(s, ref i, tokens))
                        continue;

                    Match? qty = MatchAt(QuantityToken, s, i);
                    if (qty != null)
                    {
                        int amount = int.Parse(qty.Groups[1].Value, CultureInfo.InvariantCulture);
                        string unit = qty.Groups[2].Value;
                        bool isStrip = unit.Equals("s", StringComparison.OrdinalIgnoreCase)
                            || unit.StartsWith("strip", StringComparison.OrdinalIgnoreCase);
                        tokens.Add(new Token
                        {
                            Kind = TokenKind.Quantity,
                            Raw = qty.Value,
                            Quantity = amount,
                            UnitType = isStrip ? "Strip" : "Box",
                            UnitsPerStrip = isStrip ? amount : null
                        });
                        i += qty.Length;
                        continue;
                    }

                    Match? num = MatchAt(NumberToken, s, i);
                    tokens.Add(new Token
                    {
                        Kind = TokenKind.Number,
                        Raw = num!.Value,
                        Number = ParseDecimal(num.Value),
                        HasDecimal = num.Value.Contains('.')
                    });
                    i += num.Length;
                    continue;
                }

                if (char.IsLetter(c))
                {
                    int start = i;
                    i = ConsumeNameRun(s, i);
                    if (i > start)
                    {
                        tokens.Add(new Token { Kind = TokenKind.Word, Raw = s.Substring(start, i - start) });
                        continue;
                    }
                }

                // Stray punctuation between tokens.
                i++;
            }

            return tokens;
        }

        private static bool TryLexStrength(string s, ref int i, List<Token> tokens)
        {
            Match? atom = MatchAt(StrengthAtom, s, i);
            if (atom == null)
                return false;

            var token = new Token { Kind = TokenKind.Strength };
            int cursor = i;
            while (true)
            {
                token.Components.Add(BuildComponent(atom));
                cursor += atom.Length;

                Match? sep = MatchAt(StrengthSeparator, s, cursor);
                if (sep == null)
                    break;
                Match? next = MatchAt(StrengthAtom, s, cursor + sep.Length);
                if (next == null)
                    break;
                cursor += sep.Length;
                atom = next;
            }

            token.Raw = s.Substring(i, cursor - i);
            tokens.Add(token);
            i = cursor;
            return true;
        }

        private static StrengthComponent BuildComponent(Match atom)
        {
            decimal value = ParseDecimal(atom.Groups[1].Value);
            string unit = CanonicalUnit(atom.Groups[2].Value);
            string? per = null;
            if (atom.Groups[4].Success)
            {
                string perNum = atom.Groups[3].Value;
                string perUnit = atom.Groups[4].Value.ToLowerInvariant();
                per = string.IsNullOrEmpty(perNum) ? perUnit : perNum + perUnit;
            }
            return new StrengthComponent(value, unit, per);
        }

        /// <summary>
        /// Consumes a name word. Letters are consumed freely; digits are consumed
        /// only when they are NOT the start of a strength/quantity/pack field, so
        /// "VitaminD3" and "CAC1000" stay whole while "Xika8mg" splits before "8mg".
        /// Stops before a currency-prefixed price so "TabsRs.100" keeps the price.
        /// </summary>
        private static int ConsumeNameRun(string s, int i)
        {
            int n = s.Length;
            while (i < n)
            {
                char c = s[i];
                if (char.IsLetter(c))
                {
                    if (MatchAt(PriceToken, s, i) != null)
                        break;
                    i++;
                    continue;
                }
                if (char.IsDigit(c))
                {
                    if (StartsStructuredNumber(s, i))
                        break;
                    while (i < n && char.IsDigit(s[i]))
                        i++;
                    continue;
                }
                break;
            }
            return i;
        }

        private static bool StartsStructuredNumber(string s, int i) =>
            MatchAt(PackToken, s, i) != null
            || MatchAt(StrengthAtom, s, i) != null
            || MatchAt(QuantityToken, s, i) != null;

        // ── Word reclassification ────────────────────────────────────────────

        private static void ReclassifyWords(List<Token> tokens)
        {
            foreach (var token in tokens)
            {
                if (token.Kind != TokenKind.Word)
                    continue;

                if (ReleaseMarkers.Contains(token.Raw))
                {
                    token.Kind = TokenKind.Release;
                    token.Canonical = token.Raw.ToUpperInvariant();
                }
                else if (FormMap.TryGetValue(token.Raw, out string? form))
                {
                    token.Kind = TokenKind.Form;
                    token.Canonical = form;
                }
            }
        }

        // ── Assembler ──────────────────────────────────────────────────────

        private static void Assemble(string descriptor, List<Token> tokens, DescriptorParseResult result)
        {
            var strength = tokens.FirstOrDefault(t => t.Kind == TokenKind.Strength);
            var form = tokens.FirstOrDefault(t => t.Kind == TokenKind.Form);
            var release = tokens.FirstOrDefault(t => t.Kind == TokenKind.Release);
            var quantity = tokens.FirstOrDefault(t => t.Kind == TokenKind.Quantity);
            var pack = tokens.FirstOrDefault(t => t.Kind == TokenKind.Pack);
            var price = tokens.FirstOrDefault(t => t.Kind == TokenKind.Price);

            // Product name = the leading run of name words (everything before the
            // first structured token). Release markers glued into those words are
            // pulled out here too.
            var nameWords = new List<string>();
            foreach (var token in tokens)
            {
                if (token.Kind != TokenKind.Word)
                    break;
                nameWords.Add(token.Raw);
            }
            string? releaseFromName = null;
            result.ProductName = CleanName(nameWords, ref releaseFromName);

            if (strength != null)
            {
                result.StrengthComponents.AddRange(strength.Components);
                result.Strength = string.Join(" + ", strength.Components.Select(c => c.Display));
            }

            result.DosageForm = form?.Canonical;
            result.ReleaseProfile = release?.Canonical ?? releaseFromName;

            if (pack != null)
            {
                result.StripsPerBox = pack.StripsPerBox;
                result.UnitsPerStrip = pack.UnitsPerStrip;
                result.PackLayout = pack.PackLayout;
                result.UnitType = pack.UnitType;
            }

            if (quantity != null)
            {
                result.Quantity = quantity.Quantity;
                result.UnitType ??= quantity.UnitType;
                result.UnitsPerStrip ??= quantity.UnitsPerStrip;
            }

            // Price: an explicit currency token wins; otherwise a trailing decimal
            // number (never a bare integer — that avoids stealing "D3" or "B12").
            bool priceFromBareNumber = false;
            if (price != null)
            {
                result.Mrp = price.Number;
            }
            else
            {
                var last = tokens.LastOrDefault();
                if (last is { Kind: TokenKind.Number, HasDecimal: true })
                {
                    result.Mrp = last.Number;
                    priceFromBareNumber = true;
                }
            }

            // Leftovers: words after the name run, plus numbers not used as price.
            int nameCount = nameWords.Count;
            for (int index = nameCount; index < tokens.Count; index++)
            {
                var token = tokens[index];
                if (token.Kind == TokenKind.Word)
                    result.UnclassifiedTokens.Add(token.Raw);
                else if (token.Kind == TokenKind.Number
                    && !(priceFromBareNumber && ReferenceEquals(token, tokens[^1])))
                    result.UnclassifiedTokens.Add(token.Raw);
            }

            result.HasStructuredSignal = result.StrengthComponents.Count > 0
                || result.DosageForm != null
                || result.ReleaseProfile != null
                || result.Quantity != null
                || result.PackLayout != null
                || result.Mrp != null;

            ScoreConfidence(result, priceFromBareNumber);
            BuildExtractedFields(result);
        }

        private static void ScoreConfidence(DescriptorParseResult result, bool priceFromBareNumber)
        {
            bool hasName = !string.IsNullOrWhiteSpace(result.ProductName);
            bool hasStrengthOrForm = result.StrengthComponents.Count > 0 || result.DosageForm != null;
            bool leftovers = result.UnclassifiedTokens.Count > 0;

            if (!hasName)
                result.Confidence = DescriptorConfidence.Low;
            else if (leftovers || !hasStrengthOrForm || priceFromBareNumber)
                result.Confidence = DescriptorConfidence.Medium;
            else
                result.Confidence = DescriptorConfidence.High;
        }

        private static void BuildExtractedFields(DescriptorParseResult result)
        {
            if (result.Confidence == DescriptorConfidence.High)
                return;
            if (!string.IsNullOrWhiteSpace(result.ProductName)) result.ExtractedFields.Add("Product Name");
            if (result.Strength != null) result.ExtractedFields.Add("Strength");
            if (result.DosageForm != null) result.ExtractedFields.Add("Dosage Form");
            if (result.ReleaseProfile != null) result.ExtractedFields.Add("Release Profile");
            if (result.Quantity != null || result.PackLayout != null) result.ExtractedFields.Add("Quantity / Pack");
            if (result.Mrp != null) result.ExtractedFields.Add("Price");
        }

        // ── Name cleaning ────────────────────────────────────────────────────

        private static string? CleanName(IReadOnlyList<string> parts, ref string? release)
        {
            if (parts.Count == 0)
                return null;

            string raw = string.Join(" ", parts);
            raw = CamelCaseSplit.Replace(raw, " ");
            raw = NameSuffixSplit.Replace(raw, " $1");
            raw = ReleaseSuffixSplit.Replace(raw, " $1");

            var kept = new List<string>();
            foreach (var word in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (ReleaseMarkers.Contains(word))
                {
                    release ??= word.ToUpperInvariant();
                    continue;
                }
                kept.Add(TitleWord(word));
            }

            string name = string.Join(" ", kept).Trim();
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        private static string TitleWord(string word)
        {
            if (word.Any(char.IsDigit))
                return word;                                   // B12, D3, CAC1000
            if (word.All(char.IsUpper) && word.Length <= 3)
                return word;                                   // GSK, HCL, CAC
            if (word.All(char.IsUpper) || word.All(char.IsLower))
                return char.ToUpperInvariant(word[0]) + word.Substring(1).ToLowerInvariant();
            return word;                                       // preserve mixed case
        }

        // ── Helpers ────────────────────────────────────────────────────────

        private static string CanonicalUnit(string unit)
        {
            string key = unit.Replace(" ", string.Empty);
            return UnitCanonical.TryGetValue(key, out string? canonical)
                ? canonical
                : key.ToLowerInvariant();
        }

        private static decimal ParseDecimal(string value) =>
            decimal.Parse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

        private static Match? MatchAt(Regex regex, string input, int start)
        {
            if (start > input.Length)
                return null;
            Match match = regex.Match(input, start);
            return match.Success && match.Index == start ? match : null;
        }
    }
}
