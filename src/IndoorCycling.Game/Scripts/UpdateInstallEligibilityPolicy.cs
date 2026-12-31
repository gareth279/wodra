/// <summary>Update installation must wait for an unfinished ride and its finalization work, but not an idle trainer connection.</summary>
public static class UpdateInstallEligibilityPolicy
{
	public static bool CanApply(bool rideIsActiveOrPaused, bool rideFinalizationPending,
		bool rideStartPending = false)
		=> !rideIsActiveOrPaused && !rideFinalizationPending && !rideStartPending;
}
