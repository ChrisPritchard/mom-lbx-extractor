using System.Text;

namespace MomExtract;

/// <summary>
/// Decodes the game's own name block out of the executable.
///
/// MAGIC.EXE (MoM.EXE in some installs) carries one run of NUL-separated strings holding,
/// in order: the 92 units, the 14 races, the realms, and the wizard retorts. The unit
/// order matches the FIGURES archives ("Spearmen", "Swordsmen", ... then the summons like
/// "Sprites", "Basilisk"), which is what makes it trustworthy rather than guessed:
///
///   0..5    hero units (Paladin, Black Knight, ...)
///   6..9    ships and siege (Trireme, Galley, Catapult, Warship)
///   10..47  racial units (Spearmen ... War Mammoths)
///   48..91  summons and monsters (Magic Spirit ... Nagas)
///
/// The matching statistics table is not located here: a plausible-looking 92x36 array in
/// the same executable failed cross-checks (Skeletons with movement 6, Great Drake with a
/// single figure), so it is deliberately not used.
/// </summary>
public static class UnitNames
{
    /// <summary>First six names are the hero classes - used to find the block.</summary>
    private static readonly byte[] Anchor =
        Encoding.ASCII.GetBytes("Paladin\0Black Knight\0Elven Archer\0Necromancer\0");

    private const string RaceAnchor = "Beastmen";

    public sealed record Roster(
        int UnitCount, List<string> Units, List<string> Races, List<string> Realms, List<string> Retorts);

    /// <summary>Returns null when the executable is missing or the block is not there.</summary>
    public static Roster? Decode(string exePath)
    {
        if (!File.Exists(exePath))
            return null;

        byte[] data = File.ReadAllBytes(exePath);
        int start = IndexOf(data, Anchor);
        if (start < 0)
            return null;

        var names = new List<string>();
        int i = start;
        while (i < data.Length)
        {
            int end = Array.IndexOf(data, (byte)0, i);
            if (end < 0 || end == i)
                break;
            string name = Encoding.Latin1.GetString(data, i, end - i);
            if (name.Any(c => c < 32 || c > 126))
                break;
            names.Add(name);
            i = end + 1;
            if (names.Count > 400)
                break;
        }

        int raceStart = names.IndexOf(RaceAnchor);
        if (raceStart < 0)
            return null;

        // After the units come race names, then the five realms, then the retorts.
        // This race list is the short form used by cost tables (12 entries, not the full
        // 14 playable races), so it documents the vocabulary rather than the race table.
        string[] realms = { "Arcane", "Nature", "Sorcery", "Chaos", "Death" };
        var units = names.Take(raceStart).ToList();
        var tail = names.Skip(raceStart).Where(n => n != "CONFIG.MOM").ToList();

        int firstRealm = tail.FindIndex(n => realms.Contains(n));
        var races = firstRealm < 0 ? tail : tail.Take(firstRealm).ToList();
        var rest = firstRealm < 0 ? new List<string>() : tail.Skip(firstRealm).ToList();
        int realmCount = rest.TakeWhile(n => realms.Contains(n)).Count();
        var realmNames = rest.Take(realmCount).ToList();
        var retorts = rest.Skip(realmCount).ToList();

        return new Roster(units.Count, units, races, realmNames, retorts);
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && haystack[i + j] == needle[j])
                j++;
            if (j == needle.Length)
                return i;
        }
        return -1;
    }
}
