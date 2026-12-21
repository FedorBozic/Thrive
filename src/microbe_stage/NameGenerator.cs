using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using ThriveScriptsShared;
using Xoshiro.PRNG64;

public class NameGenerator : IRegistryType
{
    // Manually named clades use the same representative epithet as the starting clade.
    public const string FounderEpithet = "thrivium";

    [JsonRequired]
    public List<string> PrefixCofix = null!;

    [JsonRequired]
    public List<string> PrefixesV = null!;

    [JsonRequired]
    public List<string> PrefixesC = null!;

    [JsonRequired]
    public List<string> CofixesV = null!;

    [JsonRequired]
    public List<string> CofixesC = null!;

    [JsonRequired]
    public List<string> SuffixesV = null!;

    [JsonRequired]
    public List<string> SuffixesC = null!;

    /// <summary>
    ///   List of all suffixes
    /// </summary>
    [JsonIgnore]
    public List<string> Suffixes = null!;

    private static readonly string[] CladeEndings =
    {
        "ota", "ia", "ida", "alia", "ata", "ina", "oidea", "ales", "aria", "antia", "ida",
    };

    /// <summary>
    ///   Unused
    /// </summary>
    public string InternalName { get; set; } = null!;

    /// <summary>
    ///   Derive one stable clade name from the stored binomial without drawing from Auto-Evo's random stream.
    ///   Related microbes often share a genus, so combine its first syllable with a stem from the epithet.
    /// </summary>
    public static string CladeName(string genus, string epithet)
    {
        if (epithet == FounderEpithet || epithet.Length == 0 || genus.Length == 0)
            return genus;

        const string vowels = "aeiouyAEIOUY";
        int prefixLength = genus.AsSpan().IndexOfAny(vowels);
        if (prefixLength < 0)
        {
            prefixLength = Math.Min(2, genus.Length);
        }
        else if (!vowels.Contains(epithet[0]))
        {
            ++prefixLength;
        }

        int stemLength = Math.Min(5, epithet.Length);
        while (stemLength > 1 && vowels.Contains(epithet[stemLength - 1]))
            --stemLength;

        // String.GetHashCode varies across processes. Include even the letters beyond the cut.
        uint hash = 0;
        foreach (char letter in genus)
            hash = unchecked(hash * 31 + letter);

        foreach (char letter in epithet)
            hash = unchecked(hash * 31 + letter);

        var ending = CladeEndings[hash % CladeEndings.Length];
        var name = string.Concat(genus.AsSpan(0, prefixLength), epithet.AsSpan(0, stemLength), ending);
        return prefixLength == 0 ? char.ToUpperInvariant(name[0]) + name[1..] : name;
    }

    public static string CladeNameFromBinomial(string name)
    {
        int separator = name.IndexOf(' ');
        return separator > 0 ? CladeName(name[..separator], name[(separator + 1)..]) : name;
    }

    public static bool IsValidCladeName(string name)
    {
        if (name.Length == 0)
            return false;

        foreach (char letter in name)
        {
            if (!char.IsAsciiLetterOrDigit(letter))
                return false;
        }

        return true;
    }

    public string GenerateCladeName()
    {
        return CladeName(GenerateNameSection(), GenerateNameSection(null, true));
    }

    /// <summary>
    ///   Generates a single name section
    /// </summary>
    public string GenerateNameSection(Random? random = null, bool lowercase = false)
    {
        random ??= new XoShiRo256starstar();

        string newName;

        if (random.Next(0, 100) >= 10)
        {
            switch (random.Next(0, 4))
            {
                case 0:
                    newName = PrefixesC.Random(random) + SuffixesV.Random(random);
                    break;
                case 1:
                    newName = PrefixesV.Random(random) + SuffixesC.Random(random);
                    break;
                case 2:
                    newName = PrefixesV.Random(random) + CofixesC.Random(random) +
                        SuffixesV.Random(random);
                    break;
                case 3:
                    newName = PrefixesC.Random(random) + CofixesV.Random(random) +
                        SuffixesC.Random(random);
                    break;
                default:
                    throw new Exception("unreachable");
            }
        }
        else
        {
            // ReSharper disable once CommentTypo
            // Developer Easter Eggs and really silly long names here
            // Our own version of wigglesoworthia for example
            switch (random.Next(0, 4))
            {
                case 0:
                case 1:
                    newName = PrefixCofix.Random(random) + Suffixes.Random(random);
                    break;
                case 2:
                    newName = PrefixesV.Random(random) + CofixesC.Random(random) +
                        Suffixes.Random(random);
                    break;
                case 3:
                    newName = PrefixesC.Random(random) + CofixesV.Random(random) +
                        Suffixes.Random(random);
                    break;
                default:
                    throw new Exception("unreachable");
            }
        }

        // TODO: DO more stuff here to improve names (remove double
        // letters when the prefix ends with and the cofix starts with
        // the same letter Remove weird things that come up like "rc"
        // (Implemented through vowels and consonants)

        // Convert first letter to lowercase
        if (lowercase)
            newName = char.ToLower(newName[0], CultureInfo.InvariantCulture) + newName.Substring(1);

        return newName;
    }

    public void Check(string name)
    {
        if (PrefixCofix.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "PrefixCofix is empty");
        }

        if (PrefixesV.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "PrefixesV is empty");
        }

        if (PrefixesC.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "PrefixesC is empty");
        }

        if (CofixesV.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "CofixesV is empty");
        }

        if (CofixesC.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "CofixesC is empty");
        }

        if (SuffixesV.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "SuffixesV is empty");
        }

        if (SuffixesC.Count < 1)
        {
            throw new InvalidRegistryDataException("NameGenerator", GetType().Name,
                "SuffixesC is empty");
        }
    }

    public void Resolve(SimulationParameters parameters)
    {
        _ = parameters;

        Suffixes = new List<string>();
        Suffixes.AddRange(SuffixesC);
        Suffixes.AddRange(SuffixesV);
    }
}
