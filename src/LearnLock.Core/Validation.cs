using System.Text.RegularExpressions;

namespace LearnLock.Core;

/// <summary>Checks config.json and content.json, so a typo by hand shows up at install time, not at a child's sign-in.</summary>
public static partial class Validation
{
	public static readonly string[] Languages = { "en", "da" };

	[GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
	private static partial Regex YoutubeIdPattern();

	[GeneratedRegex("^[a-z0-9][a-z0-9-]{0,40}$")]
	private static partial Regex IdPattern();

	[GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
	private static partial Regex ColorPattern();

	public static List<string> CheckConfig(AppConfig config)
	{
		var errors = new List<string>();
		if (!Languages.Contains(config.Language))
		{
			errors.Add($"language must be one of: {string.Join(", ", Languages)}.");
		}

		if (config.Frequency is not (Frequencies.EveryLogon or Frequencies.OncePerDay))
		{
			errors.Add($"frequency must be \"{Frequencies.EveryLogon}\" or \"{Frequencies.OncePerDay}\".");
		}

		if (config.QuestionsPerQuiz is < 1 or > 30)
		{
			errors.Add("questionsPerQuiz must be between 1 and 30.");
		}

		if (config.PassPercent is < 1 or > 100)
		{
			errors.Add("passPercent must be between 1 and 100.");
		}

		if (config.OnFail is not (FailModes.Rewatch or FailModes.Retry))
		{
			errors.Add($"onFail must be \"{FailModes.Rewatch}\" or \"{FailModes.Retry}\".");
		}

		if (config.OfflineFallback is not (OfflineModes.Quiz or OfflineModes.Pin))
		{
			errors.Add($"offlineFallback must be \"{OfflineModes.Quiz}\" or \"{OfflineModes.Pin}\".");
		}

		return errors;
	}

	public static List<string> CheckContent(LessonContent content, int questionsPerQuiz)
	{
		var errors = new List<string>();
		if (content.Topics.Count is < 1 or > 6)
		{
			errors.Add("There must be between 1 and 6 topics.");
		}

		var topicIds = new HashSet<string>(StringComparer.Ordinal);
		var videoIds = new HashSet<string>(StringComparer.Ordinal);
		foreach (Topic topic in content.Topics)
		{
			string where = $"topic '{topic.Id}'";
			if (!IdPattern().IsMatch(topic.Id))
			{
				errors.Add($"{where}: id must be lower-case letters, digits and dashes.");
			}

			if (!topicIds.Add(topic.Id))
			{
				errors.Add($"{where}: id is used twice.");
			}

			foreach (string language in Languages)
			{
				if (!topic.Title.TryGetValue(language, out string? title) || string.IsNullOrWhiteSpace(title))
				{
					errors.Add($"{where}: title is missing for language '{language}'.");
				}
			}

			if (!ColorPattern().IsMatch(topic.Color))
			{
				errors.Add($"{where}: color must look like #4C6EF5.");
			}

			if (topic.Videos.Count == 0)
			{
				errors.Add($"{where}: has no videos.");
			}

			foreach (Video video in topic.Videos)
			{
				CheckVideo(video, $"{where}, video '{video.Id}'", questionsPerQuiz, videoIds, errors);
			}
		}

		return errors;
	}

	private static void CheckVideo(Video video, string where, int questionsPerQuiz, HashSet<string> videoIds, List<string> errors)
	{
		if (!IdPattern().IsMatch(video.Id))
		{
			errors.Add($"{where}: id must be lower-case letters, digits and dashes.");
		}

		if (!videoIds.Add(video.Id))
		{
			errors.Add($"{where}: id is used twice (video ids must be unique across all topics).");
		}

		if (!YoutubeIdPattern().IsMatch(video.YoutubeId))
		{
			errors.Add($"{where}: youtubeId must be the 11 characters after watch?v= in the YouTube link.");
		}

		if (string.IsNullOrWhiteSpace(video.Title))
		{
			errors.Add($"{where}: title is missing.");
		}

		if (video.Seconds is < 30 or > 3600)
		{
			errors.Add($"{where}: seconds (the video's length) must be between 30 and 3600.");
		}

		if (video.Questions.Count < questionsPerQuiz)
		{
			errors.Add($"{where}: has {video.Questions.Count} questions, needs at least {questionsPerQuiz} (questionsPerQuiz).");
		}

		var questionIds = new HashSet<string>(StringComparer.Ordinal);
		foreach (Question question in video.Questions)
		{
			string q = $"{where}, question '{question.Id}'";
			if (string.IsNullOrWhiteSpace(question.Id) || !questionIds.Add(question.Id))
			{
				errors.Add($"{q}: id is missing or used twice in this video.");
			}

			if (string.IsNullOrWhiteSpace(question.Text))
			{
				errors.Add($"{q}: text is missing.");
			}

			if (question.Options.Count is < 2 or > 6)
			{
				errors.Add($"{q}: needs 2 to 6 options.");
			}

			if (question.Options.Any(string.IsNullOrWhiteSpace))
			{
				errors.Add($"{q}: an option is empty.");
			}

			if (question.Options.Select(o => o.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != question.Options.Count)
			{
				errors.Add($"{q}: two options are the same.");
			}

			if (question.Answer < 0 || question.Answer >= question.Options.Count)
			{
				errors.Add($"{q}: answer must be the number of the right option, counting from 0.");
			}
		}
	}
}
