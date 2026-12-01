namespace LocalGPT.Services
{
    /// <summary>
    /// Bounds partial answers carried into final-answer recovery.
    /// </summary>
    public sealed partial class MultiModelCouncilService
    {
        /// <summary>Runtime value bounding excerpts in final-answer recovery.</summary>
        private const string FinalRecoveryTaskExcerptCharactersKey = "CouncilFinalRecoveryTaskExcerptCharacters";

        /// <summary>Reads the configured excerpt size for final-answer recovery.</summary>
        /// <param name="logger">Logger used for bounded diagnostics.</param>
        /// <returns>Excerpt characters, at least 1000.</returns>
        private int ReadFinalRecoveryExcerptCharacters(ILogger logger)
        {
            try
            {
                return Math.Max(1000, runtimePolicy.GetInt(FinalRecoveryTaskExcerptCharactersKey));
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Runtime value {Key} is unavailable; final-answer recovery uses a 6000 character task excerpt.", FinalRecoveryTaskExcerptCharactersKey);
                return 6000;
            }
        }
    }
}
