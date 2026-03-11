using System;
using System.Collections.Generic;
using Windows.Globalization;

namespace Markora;

internal static class Localization
{
    public static string GetLanguageDisplayName(string languageTag)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
            return languageTag;

        if (string.Equals(languageTag, "pt-BR", StringComparison.OrdinalIgnoreCase))
            return "Português (Brasil)";

        if (string.Equals(languageTag, "en-US", StringComparison.OrdinalIgnoreCase))
            return "English (United States)";

        try
        {
            var lang = new Language(languageTag);
            return string.IsNullOrWhiteSpace(lang.NativeName) ? languageTag : lang.NativeName;
        }
        catch
        {
            return languageTag;
        }
    }

    public static string? GetLanguageOverride()
    {
        try
        {
            var tag = ApplicationLanguages.PrimaryLanguageOverride;
            return string.IsNullOrWhiteSpace(tag) ? null : tag;
        }
        catch
        {
            return null;
        }
    }

    public static IEnumerable<string> GetLanguageCandidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Yield(string tag, List<string> list)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return;

            if (seen.Add(tag))
                list.Add(tag);
        }

        var result = new List<string>();

        try
        {
            // 1) explicit override (if any)
            var overrideTag = GetLanguageOverride();
            if (!string.IsNullOrWhiteSpace(overrideTag))
            {
                Yield(overrideTag, result);

                int dash = overrideTag.IndexOf('-');
                string family = dash > 0 ? overrideTag[..dash] : overrideTag;
                if (family.Equals("en", StringComparison.OrdinalIgnoreCase))
                    Yield("en-US", result);
                else if (family.Equals("pt", StringComparison.OrdinalIgnoreCase))
                    Yield("pt-BR", result);
            }

            // 2) system language list
            foreach (string tag in ApplicationLanguages.Languages)
            {
                Yield(tag, result);

                int dash = tag.IndexOf('-');
                if (dash <= 0)
                    continue;

                string family = tag[..dash];

                if (family.Equals("en", StringComparison.OrdinalIgnoreCase))
                    Yield("en-US", result);
                else if (family.Equals("pt", StringComparison.OrdinalIgnoreCase))
                    Yield("pt-BR", result);
            }
        }
        catch
        {
            // ignore
        }

        // Default/fallback language for this project.
        Yield("pt-BR", result);

        return result;
    }

    public static string GetPrimaryLanguageTag(string fallback = "pt-BR")
    {
        try
        {
            var overrideTag = GetLanguageOverride();
            if (!string.IsNullOrWhiteSpace(overrideTag))
                return overrideTag;

            return ApplicationLanguages.Languages.Count > 0 ? ApplicationLanguages.Languages[0] : fallback;
        }
        catch
        {
            return fallback;
        }
    }
}
