namespace LearnLock.Core;

/// <summary>Decides at start-up whether this sign-in still needs the lesson.</summary>
public static class Gate
{
	public static string DateKey(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

	public static bool ShouldLock(AppConfig config, LockState state, DateOnly today, string sessionKey)
	{
		// The scheduled task starts LearnLock again every minute, so a child who closes it from Task Manager
		// is locked again. Once this sign-in has been unlocked, those restarts must do nothing.
		if (!string.IsNullOrEmpty(sessionKey) && string.Equals(state.UnlockedSessionKey, sessionKey, StringComparison.Ordinal))
		{
			return false;
		}

		if (config.Frequency == Frequencies.OncePerDay && state.LastPassedDate == DateKey(today))
		{
			return false;
		}

		return true;
	}

	public static void MarkUnlocked(LockState state, DateOnly today, string sessionKey, bool passedQuiz)
	{
		state.UnlockedSessionKey = sessionKey;
		if (passedQuiz)
		{
			state.LastPassedDate = DateKey(today);
		}
	}
}

/// <summary>Picks the video for a topic: one the child has not seen recently, at random among those.</summary>
public static class VideoPicker
{
	public const int HistoryLimit = 50;

	public static Video? Pick(Topic topic, IReadOnlyList<string> history, Random random, IReadOnlySet<string>? exclude = null)
	{
		List<Video> candidates = topic.Videos.Where(v => exclude is null || !exclude.Contains(v.Id)).ToList();
		if (candidates.Count == 0)
		{
			return null;
		}

		// Rank by when each video was last watched: never watched first, then the longest ago.
		int LastSeen(Video v)
		{
			for (int i = history.Count - 1; i >= 0; i--)
			{
				if (history[i] == v.Id)
				{
					return i;
				}
			}

			return -1;
		}

		int best = candidates.Min(LastSeen);
		List<Video> pool = candidates.Where(v => LastSeen(v) == best).ToList();
		return pool[random.Next(pool.Count)];
	}

	public static void Remember(LockState state, string videoId)
	{
		state.History.Add(videoId);
		if (state.History.Count > HistoryLimit)
		{
			state.History.RemoveRange(0, state.History.Count - HistoryLimit);
		}
	}
}
