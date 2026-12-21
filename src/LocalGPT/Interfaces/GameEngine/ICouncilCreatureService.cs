using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.GameEngine;

namespace LocalGPT.Interfaces.GameEngine;

/// <summary>Converts a reviewed Council avatar into native game inputs without executing it.</summary>
public interface ICouncilCreatureService
{
    /// <summary>Creates a roster entry for any Council-driven duel accepting an entrant seed.</summary>
    GameEntrantSeed Entrant(CouncilCreature creature, string owner, string member);

    /// <summary>Builds a reusable scene with text and pixel art for the same animation.</summary>
    GameSceneDocument Scene(CouncilCreature creature, CreaturePose pose, GameSceneArtworkMode mode);

    /// <summary>Appends an independent actor and animation to an editable scene after curation.</summary>
    void Place(GameSceneDocument scene, CouncilCreature creature, CreaturePose pose, int x, int y);
}
