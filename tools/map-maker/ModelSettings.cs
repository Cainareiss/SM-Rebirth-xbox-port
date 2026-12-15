namespace MapMaker;

/// <summary>
/// What is asked of Map Rando's map generator for a map: MapRandomizer's own request (rust/maprando/src/map_repository.rs)
/// with the settings of its default preset (rust/data/presets/full-settings/Default.json). Its model was trained to make
/// maps to many such settings and is told which, so each is told it in the order it was trained with.
/// </summary>
internal static class ModelSettings
{
    /// <summary>The map's cells across and down (map_size).</summary>
    public const int Size = 72;

    /// <summary>How many proposals are drawn for a step (shortlist_candidates), how many that make nothing invalid are chosen from (recommended_candidates), and how many of those may be one placement in different areas while there are others (max_candidate_areas_per_placement).</summary>
    public const int Shortlist = 1024, Candidates = 8, AreasPerPlacement = 2;

    /// <summary>The most cells across and down an area's rooms may span, the cells beyond their doors among them (area_bounding_box).</summary>
    public const int AreaWidth = 62, AreaHeight = 31;

    /// <summary>The fewest and most cells of an area (min_area_size, max_area_size).</summary>
    public const int LeastArea = 80, MostArea = 400;

    /// <summary>The most doors passed on the way round that a room of several parts lacks (max_return_distance).</summary>
    public const int MostReturn = 11;

    /// <summary>The most doors passed from any part of a room to any other (max_graph_diameter).</summary>
    public const int MostDiameter = 42;

    /// <summary>How freely a placement is chosen among the candidates, and proposals among all there are: the lower, the surer the best is.</summary>
    public const float Temperature = 0.04f, ProposalTemperature = 0.02f;

    /// <summary>Where Samus begins, the room and node of sm-json-data, and the skill the way to a first item is judged by, wall jumps allowed.</summary>
    public static readonly (int Room, int Node) Start = (8, 5);

    public const string Skill = "Basic";

    /// <summary>How much each thing of a map is worth.</summary>
    public const float RewardDoor = 1, RewardConnection = 1, RewardToilet = 1, RewardPhantoonPair = 1, RewardPhantoonArea = 1, RewardLandmark = 1,
        RewardInitialItem = 1, RewardDiameter = 0.2f, RewardSave = 0.2f, RewardRefill = 0.1f, RewardMissingWay = 2, RewardAreasJoined = 1,
        RewardAreaSize = 1, RewardMapStation = 1, RewardAreaX = 10, RewardAreaY = 10;

    /// <summary>How strongly the model is kept from joining the same doors map after map (door_balance_strength).</summary>
    public const float DoorBalance = 0.5f;

    /// <summary>How likely a room with a little, some and much water is to be in Maridia, and one so hot in Norfair.</summary>
    public static readonly float[] Wet = [0.5f, 0.6f, 0.7f], Hot = [0.5f, 0.6f, 0.7f];

    /// <summary>How many rooms each area is to have, as shares of all, and the cell its middle is to be near.</summary>
    public static readonly float[] AreaRooms = [150, 200, 200, 100, 200, 100], AreaX = [16, 10, 40, 48, 40, 16], AreaY = [12, 32, 64, 12, 32, 24];

    public const int Maridia = 4, Norfair = 2;

    /// <summary>The settings as the model is told them (GENERATION_VARIABLE_FLOAT_FIELDS), without the last two, where Samus begins and the skill, which it is told as one of so many each.</summary>
    public static float[] Told() =>
    [
        MathF.Log(Temperature), MathF.Log(ProposalTemperature),
        RewardDoor, RewardConnection, RewardToilet, RewardPhantoonPair, RewardPhantoonArea,
        0, // reward_success
        .. Enumerable.Repeat(RewardLandmark, AreaRooms.Length),
        0, // reward_frontier
        RewardDiameter,
        .. Wet, .. Hot,
        RewardSave, RewardRefill, RewardMissingWay, DoorBalance, MostReturn, MostDiameter, RewardAreasJoined,
        0, // reward_area_crossing
        RewardAreaSize, RewardMapStation, RewardAreaX, RewardAreaY,
        .. AreaRooms.Select(rooms => rooms / AreaRooms.Sum()),
        .. AreaX.Select(x => x / Size), .. AreaY.Select(y => y / Size),
        .. Enumerable.Repeat(1f, AreaRooms.Length), // each landmark is kept in its area
        1, 1, // no two saves, and no two refill stations, near
        RewardInitialItem,
    ];
}
