using System;
using System.Collections.Generic;

namespace Telaelus.Sim.Space;

/// <summary>
/// The names of a server's systems: two words, an adjective and a place ("Amber Reach"), one name
/// per system id. The server seed shuffles the ids, and the shuffled id's two bytes pick the words,
/// so no two systems on a server share a name and a name leads back to its id.
/// </summary>
public static class SystemNames
{
    // Each list is exactly 256 words, one per byte value. Replace a word in place to rename the
    // systems that use it; never reorder or resize a list, which would rename every system.
    private static readonly string[] AdjectiveWords =
    {
        "Aged", "Aglow", "Amber", "Ancient", "Arid", "Ashen", "Austere", "Autumn", "Azure", "Black",
        "Blazing", "Bleak", "Blithe", "Blue", "Bold", "Brave", "Brazen", "Bright", "Brisk", "Broken",
        "Bronze", "Buried", "Burning", "Calm", "Ceaseless", "Cerulean", "Clear", "Cloudy", "Cobalt",
        "Cold", "Cool", "Coral", "Crimson", "Crooked", "Dappled", "Daring", "Dark", "Dawning",
        "Dazzling", "Deep", "Dim", "Distant", "Dormant", "Dreaming", "Drifting", "Dusky", "Dusty",
        "Eager", "Early", "Earnest", "Ebon", "Eerie", "Elder", "Elusive", "Emerald", "Endless",
        "Enduring", "Errant", "Eternal", "Evening", "Fabled", "Faded", "Fading", "Faint", "Faithful",
        "Fallen", "Fierce", "Fiery", "First", "Flaring", "Fleeting", "Foggy", "Forgotten", "Frail",
        "Free", "Fresh", "Frigid", "Frosted", "Frozen", "Gaunt", "Gentle", "Gilded", "Glacial",
        "Gleaming", "Gloomy", "Glowing", "Golden", "Grand", "Grave", "Gray", "Green", "Grim",
        "Guarded", "Gusty", "Hallowed", "Harsh", "Haunted", "Hazy", "Hidden", "High", "Hopeful",
        "Humble", "Hushed", "Icy", "Indigo", "Inner", "Ivory", "Jade", "Jagged", "Keen", "Kind",
        "Kindled", "Languid", "Last", "Lasting", "Late", "Lavender", "Light", "Lilac", "Lofty", "Lone",
        "Lonely", "Long", "Lost", "Lucid", "Lucky", "Luminous", "Lunar", "Mellow", "Merry", "Midnight",
        "Mighty", "Mild", "Misty", "Morning", "Mournful", "Murky", "Muted", "Mystic", "Nameless",
        "Narrow", "New", "Nimble", "Noble", "Northern", "Ochre", "Old", "Olive", "Opal", "Open",
        "Orange", "Outer", "Pale", "Patient", "Peaceful", "Pearly", "Pensive", "Placid", "Polar",
        "Primal", "Proud", "Purple", "Quaint", "Quiet", "Radiant", "Ragged", "Rapid", "Red", "Remote",
        "Resolute", "Restful", "Restless", "Rising", "Roaming", "Rosy", "Rough", "Royal", "Ruby",
        "Rugged", "Russet", "Rustic", "Sable", "Sacred", "Sapphire", "Scarlet", "Secret", "Serene",
        "Setting", "Shaded", "Shadowed", "Sharp", "Shining", "Shrouded", "Silent", "Silken", "Silver",
        "Sleeping", "Sleepy", "Smoky", "Soft", "Solemn", "Somber", "Southern", "Sparkling", "Spectral",
        "Stark", "Starlit", "Steady", "Steep", "Stern", "Still", "Stoic", "Stormy", "Strange",
        "Sunken", "Sunlit", "Swift", "Tall", "Tame", "Tawny", "Tender", "Tidal", "Timeless",
        "Tranquil", "Twilight", "Twin", "Umber", "Unbroken", "Untamed", "Upper", "Valiant", "Vast",
        "Veiled", "Velvet", "Verdant", "Vigilant", "Violet", "Vivid", "Waking", "Wandering", "Waning",
        "Warm", "Waxing", "Western", "White", "Wide", "Wild", "Windy", "Winter", "Wistful", "Withered",
        "Worn", "Woven", "Yellow", "Yonder", "Young"
    };

    private static readonly string[] PlaceWords =
    {
        "Abbey", "Acre", "Aerie", "Alcove", "Anchor", "Anchorage", "Arbor", "Arch", "Archway", "Arena",
        "Atoll", "Atrium", "Avenue", "Bank", "Barrow", "Basin", "Bastion", "Bay", "Beach", "Beacon",
        "Bend", "Bight", "Bluff", "Bough", "Boundary", "Bower", "Breach", "Bridge", "Brink", "Brook",
        "Burrow", "Butte", "Cairn", "Camp", "Canal", "Canyon", "Cape", "Cascade", "Castle", "Causeway",
        "Cavern", "Cay", "Chamber", "Channel", "Chapel", "Chasm", "Citadel", "Cleft", "Cliff",
        "Cloister", "Coast", "Column", "Corner", "Corridor", "Cove", "Cradle", "Crag", "Crater",
        "Creek", "Crescent", "Crest", "Crossing", "Crown", "Curve", "Dale", "Dell", "Delta", "Descent",
        "Divide", "Dock", "Domain", "Dome", "Drift", "Dune", "Eddy", "Edge", "Enclave", "Estuary",
        "Expanse", "Falls", "Fathom", "Fen", "Ferry", "Fjord", "Flats", "Ford", "Forge", "Fork",
        "Fort", "Fortress", "Foundry", "Fountain", "Frontier", "Furrow", "Gallery", "Gap", "Garden",
        "Garrison", "Gate", "Gateway", "Glade", "Glen", "Gorge", "Grange", "Grotto", "Grove", "Gulch",
        "Gulf", "Gully", "Hall", "Hamlet", "Harbor", "Haven", "Headland", "Hearth", "Heath", "Heights",
        "Hermitage", "Hill", "Hollow", "Homestead", "Horizon", "House", "Inlet", "Island", "Isle",
        "Islet", "Isthmus", "Jetty", "Junction", "Keep", "Knoll", "Lagoon", "Landing", "Lantern",
        "Lattice", "Ledge", "Lighthouse", "Limit", "Loch", "Lock", "Lodge", "Lookout", "Manor",
        "Marina", "Marsh", "Maze", "Meadow", "Mere", "Mesa", "Mill", "Mire", "Moat", "Monolith",
        "Moor", "Mooring", "Mound", "Mount", "Narrows", "Nest", "Notch", "Oasis", "Obelisk", "Orchard",
        "Outlook", "Overlook", "Palace", "Pass", "Passage", "Pasture", "Pavilion", "Peak", "Pier",
        "Pillar", "Pinnacle", "Place", "Plain", "Plateau", "Plaza", "Point", "Port", "Portal",
        "Prairie", "Precipice", "Promenade", "Province", "Quarry", "Quay", "Rampart", "Range",
        "Rapids", "Ravine", "Reach", "Reef", "Refuge", "Rest", "Retreat", "Ridge", "Rift", "Rim",
        "Rise", "River", "Road", "Roost", "Ruin", "Run", "Sanctuary", "Shallows", "Shelf", "Shelter",
        "Shoal", "Shore", "Shrine", "Slope", "Sound", "Spire", "Spit", "Spring", "Spur", "Steppe",
        "Strait", "Strand", "Stream", "Summit", "Swale", "Tarn", "Temple", "Terrace", "Thicket",
        "Threshold", "Tier", "Tor", "Tower", "Trace", "Track", "Trail", "Trench", "Tunnel", "Vale",
        "Valley", "Vault", "Veranda", "Verge", "Vista", "Wall", "Ward", "Warren", "Watch", "Way",
        "Weald", "Weir", "Well", "Wharf", "Wold", "Woodland", "Yard"
    };

    // The shuffle's own constant for names, so other shuffles of the ids (StartSystems) are unrelated.
    private const uint NameSalt = 0x4E414D45;

    public static IReadOnlyList<string> Adjectives => AdjectiveWords;

    public static IReadOnlyList<string> Places => PlaceWords;

    /// <summary>A system's name on a server.</summary>
    public static string Of(int serverSeed, ushort id)
    {
        ushort shuffled = IdShuffle.Forward(serverSeed, NameSalt, id);
        return $"{AdjectiveWords[shuffled >> 8]} {PlaceWords[shuffled & 0xFF]}";
    }

    /// <summary>The id of the system with a name on a server, ignoring case; null when no system has it.</summary>
    public static ushort? IdOf(int serverSeed, string name)
    {
        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2)
        {
            return null;
        }
        int adjective = Array.FindIndex(AdjectiveWords, w => w.Equals(words[0], StringComparison.OrdinalIgnoreCase));
        int place = Array.FindIndex(PlaceWords, w => w.Equals(words[1], StringComparison.OrdinalIgnoreCase));
        return adjective < 0 || place < 0 ? null : IdShuffle.Back(serverSeed, NameSalt, (ushort)(adjective << 8 | place));
    }
}
