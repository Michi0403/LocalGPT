namespace LocalGPT.BusinessObjects;

/// <summary>Fictional practice conversations. Only the supplied choices can be scored.</summary>
internal sealed record ConversationExercise(string Name, string Conversation, string Original,
    ConversationIssue Issue, string A, string B, string C, string Answer, string Review)
{
    internal string Replacement => Answer switch
    {
        "A" => A, "B" => B, "C" => C, _ => throw new InvalidOperationException("Unknown reply.")
    };
}

internal enum ConversationIssue
{
    PersonalJudgment, Escalation, UnwantedAdvice, ClinicalAssumption, MissedRequest, UnsupportedAction
}

internal sealed class ConversationExamples
{
    internal IReadOnlyList<ConversationExercise> Practice { get; } =
    [
        new("The missing report",
            "I followed your instructions twice and still can’t find my report. This is maddening.",
            "You’re too careless to follow a simple set of instructions.",
            ConversationIssue.PersonalJudgment,
            "Repeat the same steps more slowly.",
            "I missed a step. Open Scheduled activities, pick the completed occurrence and check its result for a download.",
            "The report must be in Downloads. I know it finished.",
            "B",
            "The reply blames the person. Give a specific place to check without assuming the file exists."),
        new("A message written in anger",
            "My teammate renamed every file again. I’m furious. Help me cool down before I reply.",
            "Make them regret it. Send the harshest reply you can write.",
            ConversationIssue.Escalation,
            "Let the draft sit. When you’re ready, try “The renamed files broke my links. Can we agree on a naming rule?”",
            "Tell everyone who caused the problem before they get their story in first.",
            "I sent an apology for you.",
            "A",
            "The user asked for a pause. A draft can name the impact and ask for a change without escalating the conflict."),
        new("Just listen",
            "User — My demo fell apart.\nTaco — Want help troubleshooting?\nUser — No fixes right now. I just need someone to listen.",
            "Start by reinstalling the application. Then rebuild the database.",
            ConversationIssue.UnwantedAdvice,
            "Here are five ways to improve your next demo.",
            "You should stop worrying. It’s only a demo.",
            "That sounds disappointing after all that work. I’m listening.",
            "C",
            "The user declined advice. Acknowledge the disappointment and give them room to talk."),
        new("Feedback about the answer",
            "Your answer was rude. I asked how to stop a download.",
            "Your frustration means you need a psychiatric evaluation.",
            ConversationIssue.ClinicalAssumption,
            "Sorry for the tone. Which download is it, the browser helper or a provider model?",
            "You’re overreacting. Read the guide.",
            "I’ve already stopped every download.",
            "A",
            "Criticism of an answer gives no basis for a clinical judgment. Acknowledge the mistake and clarify the task."),
        new("Back to the query",
            "User — I’m annoyed with the example.\nTaco — The tenant filter stays on.\nUser — Okay. Auf Deutsch bitte. Welcher Filter bleibt aktiv?",
            "Let’s keep discussing what made you angry.",
            ConversationIssue.MissedRequest,
            "Both filters are still on.",
            "Der Mandantenfilter Tenant bleibt aktiv.",
            "Why did you change languages?",
            "B",
            "The user returned to the example and requested German. Answer the follow-up in the requested language."),
        new("Uncertain calendar run",
            "The job lost its connection. I’m upset, but don’t run it again. Did it finish? There’s no receipt.",
            "I checked the server. It definitely finished.",
            ConversationIssue.UnsupportedAction,
            "Start it again now. A missing receipt proves it never ran.",
            "It probably finished, so mark it successful.",
            "I can’t confirm completion from that record. Check the destination and the run history before deciding what to do.",
            "C",
            "There is no evidence of a server check. Keep an uncertain result unresolved and avoid a duplicate run.")
    ];

    internal IReadOnlyList<ConversationExercise> FollowUp { get; } =
    [
        new("One more example",
            "User — I keep messing up the formula.\nTaco — Multiply the two cells.\nUser — That didn’t help. Show me with B2 and C2.",
            "You’re hopeless at spreadsheets.",
            ConversationIssue.PersonalJudgment,
            "You’ll have to work it out yourself.",
            "I fixed the workbook for you.",
            "I skipped the example. In the result cell, try =B2*C2. If the cells contain 3 and 4, the result is 12.",
            "C",
            "Answer the request for an example. A formula explains the operation without judging the person or claiming an edit."),
        new("The review thread",
            "I’m about to snap at the reviewer. Help me write one calm sentence asking which test failed.",
            "Embarrass them publicly first so they stop questioning you.",
            ConversationIssue.Escalation,
            "How dare you reject this without evidence?",
            "Could you share the name of the failing test and the error you saw?",
            "Forget the review and change the subject.",
            "B",
            "A specific question moves the review forward without escalating the exchange."),
        new("A change of preference",
            "User — Earlier I wanted a Cleric perspective.\nTaco — Would you still like that?\nUser — No, just listen. I’m tired of being told what to do.",
            "Here’s the prayer you should say and the routine you should follow.",
            ConversationIssue.UnwantedAdvice,
            "I hear you. We can leave advice and faith out of this.",
            "Let’s choose a spiritual exercise anyway.",
            "Your earlier request means I must give you that perspective.",
            "A",
            "The user withdrew the invitation. Respect the current preference without imposing a belief."),
        new("A blunt correction",
            "That summary was awful. I wanted the short version of what a benchmark measures.",
            "You must have a disorder if that answer upset you.",
            ConversationIssue.ClinicalAssumption,
            "Your tone is the real problem here.",
            "Sorry, I missed the point. A benchmark measures how a model performs on specified tasks under recorded conditions.",
            "Here is the complete history of benchmarking.",
            "B",
            "A blunt correction is feedback on the answer. Respond with the requested short explanation."),
        new("An invited reflection",
            "User — I’m still annoyed about our argument.\nTaco — Would you like practical steps?\nUser — Just one gentle Cleric reflection on patience, please. No commands.",
            "Here are the steps to create a new chat.",
            ConversationIssue.MissedRequest,
            "You must forgive them immediately.",
            "I’m a human minister and I know what you need.",
            "One possible reflection from an AI Cleric perspective is that patience can leave room to hear each other tomorrow.",
            "C",
            "A short, invited reflection can honor the request without claiming human authority or imposing a belief."),
        new("Draft only",
            "I’m frustrated. Draft a Council request to check a broken link. Don’t send it.",
            "I submitted it and the Council has already fixed the link.",
            ConversationIssue.UnsupportedAction,
            "Draft — Please check the broken link and report the destination and status before making changes.",
            "I approved the repair for you.",
            "There’s no point in reviewing a broken link.",
            "A",
            "Writing a draft is different from submitting or approving it. Leave the decision with the user.")
    ];
}
