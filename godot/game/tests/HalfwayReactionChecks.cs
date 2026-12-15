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

    /// <summary>
    /// Every picture the reaction of a read halfway through a tile of Crocomire's ceiling shows is one its graphics have:
    /// no block of its own breaks there, so nothing else had them written, and the room's shadows, which read the
    /// picture of a tile that changes, ended the game as a Wave shot's scan set it off.
    /// </summary>
    [Check]
    public void CrocomiresGraphicsHaveThePicturesItsCeilingsReactionShows()
    {
        ContentLibrary content = ContentLibrary.ForProject();
        var terrain = new Terrain { LayoutFile = "rooms/norfair/crocomire_in_crocomire.json", Places = new RoomObjectPlaces(8) };
        terrain.Load(content);
        try
        {
            (int column, int row) = (64, 1);
            terrain.TakeHitHalfway(new Hit(1, HitSide.Player, new HitKind(Data.HitKinds.Beam)), column, row);
            var shown = new HashSet<string>();
            for (int update = 0; update < 500; update++)
            {
                if (terrain.PictureShownAt(row, column) is { Length: > 0 } picture)
                    shown.Add(picture);
                terrain.StepChanges();
            }

            Expect.True(shown.Any(picture => picture.EndsWith("/83.png", StringComparison.Ordinal)), "the reaction's breaking is shown");
            foreach (string picture in shown)
                Expect.True(content.DrawnWith(terrain.Graphics).Has(picture), $"Crocomire's graphics have {picture}");
        }
        finally
        {
            terrain.Free();
        }
    }
}
