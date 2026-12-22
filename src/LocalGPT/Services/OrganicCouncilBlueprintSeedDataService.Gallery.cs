using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Builds the gallery preset for planning and assembling media.</summary>
public sealed partial class OrganicCouncilBlueprintSeedDataService
{
    private OrganicCouncilTeamDefinition CreateGalleryTeam()
    {
        try
        {
            return new()
    {
        Key = "publisher-gallery",
        DisplayName = "PublisherStudio gallery design",
        Purpose = "Plan a native gallery publication with an approved local image model. Design only until the user reviews the batch.",
        Roles =
        [
            new() { Role = "Art director", Expertise = "Visual identity, typography, colour contrast, page layout and interaction", Responsibility = "Choose a distinctive accessible design from the brief." },
            new() { Role = "Media author", Expertise = "Diffusion prompts and gallery sequencing", Responsibility = "Plan each image, meaningful caption and seed." },
            new() { Role = "Publication reviewer", Expertise = "PublisherStudio galleries, mobile navigation and accessibility", Responsibility = "Review design and supply the structured final plan." }
        ],
        ArchitectureContracts = ["The proposal contains data only. Do not execute tools, publish or assert that files already exist."],
        WorkflowSteps =
        [
            Step("gallery-direction", "Design the publication", 10, "Design", "Art director",
                "Choose the visual direction, navigable sections, palette, composition, welcome animation and menu. Explain the choices briefly. Brief: {{UserPrompt}}", "LeaderSingle"),
            Step("gallery-shots", "Direct the image model", 20, "Planning", "Media author",
                "Create distinct prompts and descriptive captions for the requested sections. Follow the art direction. No HTML. Brief: {{UserPrompt}}\nDirection: {{Transcript}}", "LeaderSingle"),
            Step("gallery-review", "Deliver the native plan", 30, "Review", "Publication reviewer",
                "Review caption fit, legibility, menu contrast, composition and distinct use cases. Repair issues. Return ONLY the complete JSON object specified by the brief. No prose or Markdown.\nProposals: {{Transcript}}\nBrief: {{UserPrompt}}", "LeaderSingle", producesFinalAnswer: true)
        ]
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OrganicCouncilBlueprintSeedDataService.CreateGalleryTeam failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
