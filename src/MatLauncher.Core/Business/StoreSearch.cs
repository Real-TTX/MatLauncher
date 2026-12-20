using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>An app the search found: how well it fits, whether it is meant or only mentions the words, and why (null: its name or line says it).</summary>
public sealed record StoreHit(AppStatus Status, double Score, bool IsStrong, string? Reason);

/// <summary>
/// The answer of a search, the best hit first. <paramref name="Meant"/> is the word the search took instead when nothing fitted what was
/// typed ("Excel" for "Exel"); <paramref name="IsPartial"/>: no app fits every word, these fit some.
/// </summary>
public sealed record StoreSearchResult(string Search, IReadOnlyList<string> Terms, IReadOnlyList<StoreHit> Hits, string? Meant, bool IsPartial);

/// <summary>
/// The search of the store and the library. It ranks instead of filtering: an app is found by its name, by what people call the task or the
/// program it replaces (<see cref="ThixApp.Keywords"/>), by its line, its category, its description and the captions of its pictures – in that
/// order of weight. Words count from their beginning, inside compounds ("speicher" in "Zwischenspeicher") and with their endings
/// ("Rechnungen"), umlauts however they are typed (ü, ue, u). Nothing found: words one or two letters off ("Exel", "Kalendr"), then apps
/// that fit some of the words.
/// </summary>
public static partial class StoreSearch
{
    private const double NameWeight = 100;
    private const double KeywordWeight = 70;
    private const double TaglineWeight = 50;
    private const double CategoryWeight = 30;
    private const double DescriptionWeight = 20;
    private const double CaptionWeight = 16;

    /// <summary>A hit below this share of the best one only mentions the words.</summary>
    private const double StrongShare = 0.4;

    private static readonly HashSet<string> SmallWords = new(
        "der die das den dem des ein eine einen einem einer und oder fur mit ohne zum zur im in am an auf aus von vom bei ist wie ich mein meine app apps programm software the a an and or for with to of on my is how program"
            .Split(' '), StringComparer.Ordinal);

    private static readonly ConditionalWeakTable<ThixApp, List<Field>> Index = new();

    private enum Kind
    {
        Name,
        Keyword,
        Tagline,
        Category,
        Description,
        Caption,
    }

    /// <summary>Searches <paramref name="apps"/>; an empty search finds nothing.</summary>
    public static StoreSearchResult Find(string search, IReadOnlyList<AppStatus> apps)
    {
        search = search.Trim();
        var terms = TermsOf(search);
        if (terms.Count == 0)
        {
            return new StoreSearchResult(search, terms, [], null, false);
        }

        var phrase = string.Concat(terms);
        var hits = Rank(apps, terms, phrase, fuzzy: false, partial: false, out _);
        if (hits.Count > 0)
        {
            return new StoreSearchResult(search, terms, hits, null, false);
        }

        hits = Rank(apps, terms, phrase, fuzzy: true, partial: false, out var meant);
        if (hits.Count > 0)
        {
            return new StoreSearchResult(search, meant.Select(Fold).ToList(), hits, string.Join(" ", meant), false);
        }

        hits = terms.Count > 1 ? Rank(apps, terms, phrase, fuzzy: false, partial: true, out _) : [];
        return new StoreSearchResult(search, terms, hits, null, hits.Count > 0);
    }

    /// <summary>The text in pieces for the result list: the words the search found are marked.</summary>
    public static IReadOnlyList<(string Text, bool IsMatch)> Mark(string text, IReadOnlyList<string> terms)
    {
        var pieces = new List<(string, bool)>();
        var position = 0;
        foreach (Match match in Word().Matches(text))
        {
            if (!WordsOf(match.Value).Any(word => terms.Any(term => Quality(term, word.Folded, inside: true) > 0)))
            {
                continue;
            }

            if (match.Index > position)
            {
                pieces.Add((text[position..match.Index], false));
            }

            pieces.Add((match.Value, true));
            position = match.Index + match.Length;
        }

        if (position < text.Length)
        {
            pieces.Add((text[position..], false));
        }

        return pieces;
    }

    private static List<StoreHit> Rank(IReadOnlyList<AppStatus> apps, List<string> terms, string phrase, bool fuzzy, bool partial, out List<string> meant)
    {
        var found = new List<(AppStatus Status, double Score, string? Reason, List<string> Meant)>();
        foreach (var status in apps)
        {
            var total = 0d;
            var matched = 0;
            (Field Field, double Score)? hidden = null;
            var words = new List<string>();
            foreach (var term in terms)
            {
                var best = Best(FieldsOf(status.App), term, fuzzy);
                if (best is not { } match)
                {
                    words.Add(term);
                    continue;
                }

                matched++;
                total += match.Score;
                words.Add(match.Word.Original);
                if (match.Field.Kind is not (Kind.Name or Kind.Tagline or Kind.Category) && (hidden is null || match.Score > hidden.Value.Score) &&
                    !Says(status.App, term))
                {
                    hidden = (match.Field, match.Score);
                }
            }

            if (matched == 0 || matched < terms.Count && !partial)
            {
                continue;
            }

            var score = total / terms.Count + PhraseBonus(status.App, phrase) + ((int)status.App.Relevance - 1) * 5;
            found.Add((status, score, hidden is { } field ? ReasonOf(field.Field, terms) : null, words));
        }

        found = found.OrderByDescending(hit => Math.Round(hit.Score, 3)).ThenBy(hit => hit.Status.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        meant = found.Count > 0 ? found[0].Meant : [];
        var strong = found.Count > 0 ? found[0].Score * StrongShare : 0;
        return found.Select(hit => new StoreHit(hit.Status, hit.Score, hit.Score >= strong, hit.Reason)).ToList();
    }

    private static (Field Field, WordForm Word, double Score)? Best(List<Field> fields, string term, bool fuzzy)
    {
        (Field, WordForm, double Score)? best = null;
        foreach (var field in fields)
        {
            foreach (var word in field.Words)
            {
                // inside a word only where the words are chosen (a name, a keyword), or a longer piece of a compound
                var quality = Quality(term, word.Folded, inside: term.Length >= 5 || field.Kind is Kind.Name or Kind.Keyword or Kind.Tagline);
                if (quality == 0 && term.Length == 1 && field.Kind == Kind.Name && word.Folded.StartsWith(term, StringComparison.Ordinal))
                {
                    quality = 0.5;
                }

                if (quality == 0 && fuzzy && field.Kind is not (Kind.Description or Kind.Caption))
                {
                    quality = Similar(term, word.Folded);
                }

                var score = quality * field.Weight;
                if (score > 0 && (best is null || score > best.Value.Score))
                {
                    best = (field, word, score);
                }
            }
        }

        return best;
    }

    /// <summary>How well a word of an app fits a term: the same 1, its beginning 0.9, the term with another ending 0.75, inside a compound 0.6, else 0.</summary>
    private static double Quality(string term, string word, bool inside) =>
        word == term ? 1
        : term.Length >= 2 && word.StartsWith(term, StringComparison.Ordinal) ? 0.9
        : word.Length >= 4 && term.Length - word.Length is > 0 and <= 3 && term.StartsWith(word, StringComparison.Ordinal) ? 0.75
        : inside && term.Length >= 4 && word.Contains(term, StringComparison.Ordinal) ? 0.6
        : 0;

    /// <summary>A word a letter or two off (longer words forgive two); the beginning of a longer word counts too, for a word not typed to its end.</summary>
    private static double Similar(string term, string word)
    {
        var allowed = term.Length >= 8 ? 2 : term.Length >= 4 ? 1 : 0;
        if (allowed == 0 || word.Length < 3 || word[0] != term[0])
        {
            return 0;
        }

        var distance = Distance(term, word);
        if (distance <= allowed)
        {
            return 0.7 - distance * 0.1;
        }

        return word.Length > term.Length && Distance(term, word[..term.Length]) <= allowed ? 0.4 : 0;
    }

    /// <summary>The number of letters to change, add, drop or swap (Damerau–Levenshtein, neighbouring letters swapped count one).</summary>
    private static int Distance(string a, string b)
    {
        var rows = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            rows[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            rows[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                rows[i, j] = Math.Min(Math.Min(rows[i - 1, j] + 1, rows[i, j - 1] + 1), rows[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    rows[i, j] = Math.Min(rows[i, j], rows[i - 2, j - 2] + 1);
                }
            }
        }

        return rows[a.Length, b.Length];
    }

    /// <summary>The whole search is a name, a keyword, or the beginning of one: "PDF unterschreiben" before every app that only has both words.</summary>
    private static double PhraseBonus(ThixApp app, string phrase)
    {
        var bonus = 0d;
        foreach (var field in FieldsOf(app))
        {
            if (field.Kind is Kind.Name or Kind.Keyword)
            {
                var full = field.Kind == Kind.Name ? 60 : 40;
                bonus = Math.Max(bonus, field.Phrase == phrase ? full : phrase.Length >= 3 && field.Phrase.StartsWith(phrase, StringComparison.Ordinal) ? full / 2d : 0);
            }
        }

        return bonus;
    }

    /// <summary>The name or the line of the app says the term already: no reason to name.</summary>
    private static bool Says(ThixApp app, string term) =>
        FieldsOf(app).Any(field => field.Kind is Kind.Name or Kind.Tagline && field.Words.Any(word => Quality(term, word.Folded, inside: true) > 0));

    private static string? ReasonOf(Field field, List<string> terms) => field.Kind switch
    {
        Kind.Keyword => F("Passt zu „{0}“", "Matches “{0}”", field.Text),
        Kind.Caption => F("Bild: {0}", "Picture: {0}", field.Text),
        Kind.Description => Snippet(field.Text, terms),
        _ => null,
    };

    /// <summary>The part of the description around the first word found, cut at words.</summary>
    private static string Snippet(string text, List<string> terms)
    {
        const int before = 34;
        const int length = 110;
        var at = Word().Matches(text).FirstOrDefault(match => WordsOf(match.Value).Any(word => terms.Any(term => Quality(term, word.Folded, inside: true) > 0)))?.Index ?? 0;
        var start = at <= before ? 0 : text.IndexOf(' ', at - before) is var space && space >= 0 && space < at ? space + 1 : at;
        var end = start + length >= text.Length ? text.Length : text.LastIndexOf(' ', start + length) is var cut && cut > at ? cut : start + length;
        return $"{(start > 0 ? "… " : "")}{text[start..end].TrimEnd(',', ';', '–', ' ')}{(end < text.Length ? " …" : "")}";
    }

    private static List<Field> FieldsOf(ThixApp app) => Index.GetValue(app, static each =>
    {
        var fields = new List<Field> { new(Kind.Name, NameWeight, each.Name), new(Kind.Name, NameWeight, each.ShortName) };
        fields.AddRange(each.Keywords.Select(keyword => new Field(Kind.Keyword, KeywordWeight, keyword)));
        fields.Add(new Field(Kind.Tagline, TaglineWeight, each.Tagline));
        if (AppCatalog.Current.Category(each.Category) is { } category)
        {
            fields.Add(new Field(Kind.Category, CategoryWeight, category.Name.De));
            fields.Add(new Field(Kind.Category, CategoryWeight, category.Name.En));
        }

        fields.Add(new Field(Kind.Description, DescriptionWeight, each.Description));
        fields.AddRange(each.Screenshots.Select(picture => new Field(Kind.Caption, CaptionWeight, picture.Caption)));
        return fields;
    });

    /// <summary>The terms of a search, each once; small words ("und", "für") only when there is nothing else.</summary>
    private static List<string> TermsOf(string search)
    {
        var terms = new List<string>();
        foreach (Match match in Word().Matches(search))
        {
            var parts = match.Value.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(Fold).ToList();
            // "E-Mail", "To-do": one word; "Docker-Container": two
            terms.AddRange(parts.Any(part => part.Length <= 2) ? [string.Concat(parts)] : parts);
        }

        terms = terms.Where(term => term.Length > 0).Distinct(StringComparer.Ordinal).Take(8).ToList();
        var meaning = terms.Where(term => !SmallWords.Contains(term)).ToList();
        return meaning.Count > 0 ? meaning : terms;
    }

    /// <summary>The forms a word is found by: "E-Mail" as "email" and "mail", "ThixMail" also as "thix" and "mail".</summary>
    private static IEnumerable<WordForm> WordsOf(string word)
    {
        yield return new WordForm(Fold(word), word);
        var parts = word.Split('-', StringSplitOptions.RemoveEmptyEntries).SelectMany(part => Camel().Split(part)).Where(part => part.Length > 1).ToList();
        foreach (var part in parts.Where(part => part.Length < word.Length))
        {
            yield return new WordForm(Fold(part), word);
        }
    }

    /// <summary>Lower case without accents; ä, ae and a are one letter, as are ö, ü and ß with ss.</summary>
    internal static string Fold(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant().Replace("ß", "ss", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                plain.Append(c);
            }
        }

        return plain.ToString().Replace("ae", "a", StringComparison.Ordinal).Replace("oe", "o", StringComparison.Ordinal).Replace("ue", "u", StringComparison.Ordinal);
    }

    private sealed class Field(Kind kind, double weight, string text)
    {
        public Kind Kind { get; } = kind;

        public double Weight { get; } = weight;

        public string Text { get; } = text;

        /// <summary>The whole text as one folded word.</summary>
        public string Phrase { get; } = Fold(text);

        public IReadOnlyList<WordForm> Words { get; } = Word().Matches(text).SelectMany(match => WordsOf(match.Value)).ToList();
    }

    private sealed record WordForm(string Folded, string Original);

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:-[\p{L}\p{N}]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    [GeneratedRegex(@"(?<=\p{Ll})(?=\p{Lu})", RegexOptions.CultureInvariant)]
    private static partial Regex Camel();
}
