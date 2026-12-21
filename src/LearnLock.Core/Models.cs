using System.Text.Json;
using System.Text.Json.Serialization;

namespace LearnLock.Core;

/// <summary>Settings the parent controls (config.json in %ProgramData%\LearnLock).</summary>
public sealed class AppConfig
{
	/// <summary>Language of the buttons and messages: "en" or "da". Questions are always as written in content.json.</summary>
	public string Language { get; set; } = "en";

	/// <summary>"everyLogon": the lesson is shown at every sign-in. "oncePerDay": only until it is passed once that day.</summary>
	public string Frequency { get; set; } = Frequencies.EveryLogon;

	public int QuestionsPerQuiz { get; set; } = 10;

	public int PassPercent { get; set; } = 70;

	/// <summary>"rewatch": a failed quiz means watching the video again first. "retry": straight back to a new quiz.</summary>
	public string OnFail { get; set; } = FailModes.Rewatch;

	/// <summary>When no video can be played (no internet): "quiz" lets the child take the quiz anyway, "pin" needs a parent.</summary>
	public string OfflineFallback { get; set; } = OfflineModes.Quiz;

	/// <summary>English subtitles on by default: the videos are in English and the children are 9 to 13.</summary>
	public bool Captions { get; set; } = true;

	/// <summary>Lets the child slow the video down (0.5x, 0.75x). Faster than normal speed is never allowed.</summary>
	public bool AllowSlowerPlayback { get; set; } = true;

	public PinHash? ParentPin { get; set; }
}

public static class Frequencies
{
	public const string EveryLogon = "everyLogon";
	public const string OncePerDay = "oncePerDay";
}

public static class FailModes
{
	public const string Rewatch = "rewatch";
	public const string Retry = "retry";
}

public static class OfflineModes
{
	public const string Quiz = "quiz";
	public const string Pin = "pin";
}

public sealed class PinHash
{
	public string Salt { get; set; } = "";
	public string Hash { get; set; } = "";
	public int Iterations { get; set; }
}

/// <summary>The lessons (content.json): topics, their videos and each video's question pool.</summary>
public sealed class LessonContent
{
	public List<Topic> Topics { get; set; } = new();
}

public sealed class Topic
{
	public string Id { get; set; } = "";
	public Dictionary<string, string> Title { get; set; } = new();
	public Dictionary<string, string> Blurb { get; set; } = new();
	public string Icon { get; set; } = "";
	public string Color { get; set; } = "#4C6EF5";
	public List<Video> Videos { get; set; } = new();
}

public sealed class Video
{
	public string Id { get; set; } = "";
	public string YoutubeId { get; set; } = "";
	public string Title { get; set; } = "";
	public string Channel { get; set; } = "";
	public int Seconds { get; set; }
	public List<Question> Questions { get; set; } = new();
}

public sealed class Question
{
	public string Id { get; set; } = "";
	public string Text { get; set; } = "";
	public List<string> Options { get; set; } = new();

	/// <summary>Index into <see cref="Options"/> of the right answer. Never sent to the page before grading.</summary>
	public int Answer { get; set; }
}

/// <summary>Per-child state (state.json in %LOCALAPPDATA%\LearnLock).</summary>
public sealed class LockState
{
	/// <summary>The day (yyyy-MM-dd, local time) the lesson was last passed.</summary>
	public string? LastPassedDate { get; set; }

	/// <summary>Identifies the Windows sign-in that was unlocked, so the one-minute relaunch does not lock it again.</summary>
	public string? UnlockedSessionKey { get; set; }

	/// <summary>Video ids, most recent last, so the child gets a new video each time where possible.</summary>
	public List<string> History { get; set; } = new();
}

public static class Json
{
	/// <summary>Lenient on read (comments, trailing commas): parents edit these files by hand.</summary>
	public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
	{
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	};

	/// <summary>Compact, for messages to the page.</summary>
	public static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web)
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	};
}
