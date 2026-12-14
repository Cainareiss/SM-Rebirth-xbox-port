using Engine.Content;
using Engine.Shared;
using Engine.Tests;
using Engine.World;

namespace Game.Tests;

/// <summary>Checks of what a read halfway through a tile shows: Frog Speedway's ceiling as a Wave shot's scan reads it (#4388).</summary>
public sealed class HalfwayReactionChecks
{
    /// <summary>
    /// A beam's read halfway through a top-row tile of Frog Speedway sets off the respawning shot block's reaction, and
    /// the tile shows its breaking pictures, then nothing while it is broken, then its regrowing, and then its own again
    /// once the reaction is over, as the cartridge's block there does.
    /// </summary>
    [Check]
    public void TheTileAHalfwayReadStartsInShowsTheReactionAndComesBack()
    {
        var terrain = new Terrain { LayoutFile = "rooms/norfair/frog_speedway_in_unheated_norfair.json", Places = new RoomObjectPlaces(8) };
        terrain.Load(ContentLibrary.ForProject());
        try
        {
            (int column, int row) = (64, 1);
            string own = terrain.PictureShownAt(row, column);
            terrain.TakeHitHalfway(new Hit(1, HitSide.Player, new HitKind(Data.HitKinds.Beam)), column, row);
            Expect.True(terrain.PictureShownAt(row, column).EndsWith("/83.png", StringComparison.Ordinal), $"the first of the breaking, not {terrain.PictureShownAt(row, column)}");

            var shown = new List<string>();
            for (int update = 0; update < 500; update++)
            {
                terrain.StepChanges();
                string now = terrain.PictureShownAt(row, column);
                if (shown.Count == 0 || shown[^1] != now)
                    shown.Add(now);
            }

            Expect.True(shown.Any(picture => picture.EndsWith("/85.png", StringComparison.Ordinal)), "the breaking's last picture is shown");
            Expect.True(shown.Contains(""), "nothing is shown while it is broken");
            Expect.Equal(own, shown[^1]);
            Expect.Equal(own, terrain.PictureShownAt(row, column));
        }
        finally
        {
            terrain.Free();
        }
    }
}
