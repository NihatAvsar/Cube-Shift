namespace CubeShift.Core
{
    /// <summary>One optional, non-queued ad opportunity per first chapter clear.
    /// No clock, Unity, PlayerPrefs, random number, network or SDK dependency.</summary>
    internal sealed class ChapterBreakAdPolicy
    {
        private enum Phase { None, Waiting, Loading, Ready, Consumed }
        private long generation;
        private int stage;
        private Phase phase;

        internal long CurrentTicket => generation;
        internal bool HasOpportunity => phase == Phase.Waiting || phase == Phase.Loading || phase == Phase.Ready;
        internal static bool Eligible(int number, bool alreadyCompleted) =>
            !alreadyCompleted && CampaignRules.IsLevel(number) &&
            number < CampaignRules.LevelCount && number % CampaignRules.ChapterSize == 0;

        // A duplicate BeginStage does not restart a completed or outstanding request. A real
        // scene change/retry invalidates the previous ticket before the new level begins.
        internal bool BeginStage(int number, bool alreadyCompleted, bool allowed)
        {
            if (!Eligible(number, alreadyCompleted)) { Cancel(); return false; }
            if (stage != number)
            {
                Cancel();
                stage = number;
                phase = allowed ? Phase.Waiting : Phase.Consumed;
            }
            else if (!allowed) Forfeit();
            return phase == Phase.Waiting;
        }

        internal bool TryBeginLoad(long ticket, bool allowed)
        {
            if (ticket != generation || phase != Phase.Waiting) return false;
            phase = allowed ? Phase.Loading : Phase.Consumed;
            return allowed;
        }

        // True only when the native handle belongs to this still-live candidate and can
        // be retained. The adapter must destroy all other successful/stale handles.
        internal bool FinishLoad(long ticket, bool succeeded, bool allowed)
        {
            if (ticket != generation || phase != Phase.Loading) return false;
            bool retained = succeeded && allowed;
            phase = retained ? Phase.Ready : Phase.Consumed;
            return retained;
        }

        internal bool Matches(int number) => stage != 0 && stage == number;
        internal bool IsReady(int number) => Matches(number) && phase == Phase.Ready;

        // Called on the actual clear, never from a load/initialization callback. Missing the
        // boundary consumes it just as definitely as showing; an ad may not interrupt later play.
        internal bool OnClear(int number, bool alreadyCompleted, bool allowed, bool canShowNow)
        {
            if (stage == 0 || stage != number) return false;
            bool show = phase == Phase.Ready && Eligible(number, alreadyCompleted) && allowed && canShowNow;
            phase = Phase.Consumed;
            return show;
        }

        // Lose the current opportunity on pause, focus loss, or network loss. Keep the
        // consumed stage identity until an actual scene transition invalidates it.
        internal void Forfeit()
        {
            if (!HasOpportunity) return;
            unchecked { ++generation; }
            phase = Phase.Consumed;
        }

        internal void Cancel()
        {
            unchecked { ++generation; }
            stage = 0;
            phase = Phase.None;
        }
    }
}
