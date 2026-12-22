using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.GameEngine;
using LocalGPT.Interfaces.GameEngine;

namespace LocalGPT.Services.GameEngine;

/// <summary>Projects the same data-only creature to the duel roster, scene engine and Godot scene document.</summary>
public sealed class CouncilCreatureService(ILogger<CouncilCreatureService> diagnosticLogger, GameSceneEngine engine) : ICouncilCreatureService
{
    private const int Width = 16, Height = 12;

    /// <inheritdoc />
    public GameEntrantSeed Entrant(CouncilCreature creature, string owner, string member)
    {
        try
        {
            Validate(creature);
            var color = Convert.ToInt32(creature.Color[1..], 16);
            // Quantize only the terminal palette. The scene and browser keep the original RGB value.
            int Cube(int shift) => (((color >> shift) & 255) * 5 + 127) / 255;
            return new GameEntrantSeed
            {
                OwnerModelName = owner, MemberModelName = member,
                Texts = new()
                {
                    ["member.name"] = creature.Name, ["member.species"] = "Taco",
                    ["member.form"] = creature.Crest, ["member.style"] = creature.Prop, ["member.trait"] = creature.Role
                },
                SpriteRows = Draw(creature, CreaturePose.Idle, false).PixelRows.Select(r => r.Replace(' ', '.')).ToList(),
                SpriteKind = "pixel", SpritePalette = [16, 16 + 36 * Cube(16) + 6 * Cube(8) + Cube(0), 71, 220, 231]
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilCreatureService.Entrant failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public GameSceneDocument Scene(CouncilCreature creature, CreaturePose pose, GameSceneArtworkMode mode)
    {
        try
        {
            Validate(creature);
            var scene = new GameSceneDocument
            {
                SceneName = creature.Label, ArtDirection = $"{creature.Crest} {creature.Icon} · {pose}",
                ArtworkMode = mode, ViewWidth = Width, ViewHeight = Height
            };
            Place(scene, creature, pose, 0, 0);
            return scene;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilCreatureService.Scene failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public void Place(GameSceneDocument scene, CouncilCreature creature, CreaturePose pose, int x, int y)
    {
        Validate(creature);
        if (!Enum.IsDefined(pose) || x < 0 || y < 0 || x >= scene.WorldWidth || y >= scene.WorldHeight)
            throw new ArgumentOutOfRangeException(nameof(pose), "Choose a valid pose and a position inside the world.");

        var first = Draw(creature, pose, false);
        var second = Draw(creature, pose, true);
        var actor = new GameSceneActor
        {
            X = x, Y = y, Color = creature.Color, Collides = false, SpriteId = first.Id,
            Kind = "creature", Glyph = creature.Crest.Length == 1 && !char.IsSurrogate(creature.Crest[0])
                ? creature.Crest : "★"
        };
        var animation = new GameSceneAnimation
        {
            TargetId = actor.Id,
            Frames = [new() { SpriteId = first.Id, DurationWorldSeconds = .42 },
                      new() { SpriteId = second.Id, DurationWorldSeconds = .32 }]
        };
        if (scene.Actors.Any(a => (int)a.X == x && (int)a.Y == y))
            throw new InvalidOperationException("Another actor occupies this cell. Choose a free position.");
        scene.Sprites.AddRange([first, second]);
        scene.Actors.Add(actor);
        scene.Animations.Add(animation);
        try
        {
            var issue = engine.Curate(scene).FirstOrDefault(f => f.BlocksAcceptance);
            if (issue is not null) throw new InvalidOperationException(issue.Message);
        }
        catch
        {
            diagnosticLogger.LogError("CouncilCreatureService.Place failed.");

            scene.Animations.Remove(animation);
            scene.Actors.Remove(actor);
            scene.Sprites.Remove(first);
            scene.Sprites.Remove(second);
            throw;
        }
    }

    private void Validate(CouncilCreature creature)
    {
        try
        {
            if (creature is not { Valid: true }) throw new InvalidDataException("Choose a saved, valid avatar.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilCreatureService.Validate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private GameSceneSprite Draw(CouncilCreature creature, CreaturePose pose, bool active)
    {
        try
        {
            // The tournament legend has five inks. Space is transparent in Game Studio and Godot.
            var pixels = Enumerable.Range(0, Height).Select(_ => new string(' ', Width).ToCharArray()).ToArray();
            void Line(int x, int y, string row) => row.CopyTo(0, pixels[y], x, row.Length);
            int dx = active && pose == CreaturePose.Attack ? 3 : 1;
            int dy = active && pose is CreaturePose.Idle or CreaturePose.Victory or CreaturePose.Evolve ? 0 : 1;
            Line(dx, dy,     "    +o+    ");
            Line(dx, dy + 1, "  +-+++--+ ");
            Line(dx, dy + 2, " -+******+#");
            Line(dx, dy + 3, " +**o*****#");
            Line(dx, dy + 4, "+*********#");
            Line(dx, dy + 5, active && pose == CreaturePose.Wait ? "+**##**##*#" : "+**#o**#o*#");
            Line(dx, dy + 6, "+**#****#*#");
            Line(dx, dy + 7, " +***##**+#");
            Line(dx, dy + 8, "  +++++++# ");
            Line(dx, dy + 9, "   ##  ##  ");
            Line(dx, dy + 10,"  ###  ### ");
            // A prop silhouette and crest remain recognizable when only a palette is available.
            var prop = creature.Prop switch
            {
                "Brush" => new[] { "   ++", "  +o+", "  #  ", " +   ", "+    " },
                "Pencil" => ["    #", "   o ", "  +  ", " +   ", "o    "],
                "Palette" => [" +++ ", "+o*-+", "+-+o+", " +o+ ", " ++  "],
                "Camera" => [" o o ", "++++#", "+o+##", "++++#", " # # "],
                "Projector" => ["  o  ", "  #  ", "+++++", "#oo+#", "+++++"],
                "Ruler" => ["  ++ ", "  #+ ", "  ++ ", "  #+ ", "  ++ "],
                "Magnifier" => ["  ++ ", " +oo+", " +oo+", " #++ ", "#    "],
                _ => []
            };
            if (prop.Length == 0) Line(dx+2, 8, "o+++++++o");
            for (var y = 0; y < prop.Length; y++)
                for (var x = 0; x < prop[y].Length; x++)
                    if (prop[y][x] != ' ') pixels[y+4][dx+7+x] = prop[y][x];
            if (active)
            {
                switch (pose)
                {
                    case CreaturePose.Attack: Line(13, 6, "o++"); break;
                    case CreaturePose.Guard: for (int y = 3; y <= 9; y++) Line(13, y, "+o"); break;
                    case CreaturePose.Recover: Line(12, 2, " - "); Line(12, 3, "---"); Line(12, 4, " - "); break;
                    case CreaturePose.Victory: Line(4, 0, "*o*o*o*"); break;
                    case CreaturePose.Evolve: Line(0, 1, "o+o"); Line(12, 1, "o+o"); Line(12, 10, "o+o"); break;
                }
            }
            var ascii = pixels.Select(row => new string(row).Replace('#', '@').Replace('*', ':').Replace('o', '.')).ToList();
            ascii[dy] = "   " + creature.Crest;
            ascii[8] = ascii[8][..9] + creature.Icon;
            return new GameSceneSprite
            {
                AsciiRows = ascii, PixelRows = pixels.Select(row => new string(row)).ToList(),
                Palette = new() { ["#"] = "#33253b", ["+"] = creature.Color, ["-"] = "#70b945", ["*"] = "#ffc658", ["o"] = "#ffffff" }
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilCreatureService.Draw failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
