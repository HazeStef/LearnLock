using System.Text.Json;
using System.Text.Json.Nodes;

namespace LearnLock.Core;

/// <summary>
/// The lock's brain. The page (web/app.js) only shows things and sends messages; every decision that
/// matters (which questions, the grade, the PIN, unlocking) is made here, and the right answers never
/// reach the page before the quiz is graded.
///
/// Messages from the page: hello, chooseTopic, videoFailed, videoWatched, startQuizOffline, retryQuiz,
/// submit, finish, pin, log. Replies: init, lesson, noVideo, quiz, result, pinResult, error.
/// </summary>
public sealed class LockController
{
	private readonly AppConfig _config;
	private readonly LessonContent? _content;
	private readonly string? _fatal;
	private readonly LockState _state;
	private readonly Random _random;
	private readonly Func<DateTime> _clock;
	private readonly string _sessionKey;
	private readonly Action<LockState> _saveState;
	private readonly Action<string> _log;
	private readonly PinGuard _pinGuard;

	private Topic? _topic;
	private Video? _video;
	private readonly HashSet<string> _failedVideos = new(StringComparer.Ordinal);
	private bool _watched;
	private bool _offlineQuizAllowed;
	private List<string>? _asked;
	private GradeResult? _lastResult;
	private int _attempt;
	private bool _passed;

	public LockController(
		AppConfig config,
		LessonContent? content,
		IReadOnlyList<string> contentErrors,
		LockState state,
		Random random,
		Func<DateTime> clock,
		string sessionKey,
		Action<LockState> saveState,
		Action<string>? log = null)
	{
		_config = config;
		_content = contentErrors.Count == 0 ? content : null;
		_fatal = _content is null ? string.Join(" ", contentErrors.DefaultIfEmpty("content.json could not be loaded.")) : null;
		_state = state;
		_random = random;
		_clock = clock;
		_sessionKey = sessionKey;
		_saveState = saveState;
		_log = log ?? (_ => { });
		_pinGuard = new PinGuard(clock);
	}

	public event Action? UnlockRequested;

	public bool IsUnlocked { get; private set; }

	public bool PinConfigured => PinHasher.IsConfigured(_config.ParentPin);

	public string Language => _config.Language;

	/// <summary>True when the lessons are broken and no parent PIN exists: the host must not lock anyone out.</summary>
	public bool MustFailOpen => _fatal is not null && !PinConfigured;

	public string? Handle(string json)
	{
		JsonObject message;
		try
		{
			message = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Not an object.");
		}
		catch (JsonException ex)
		{
			return Error($"Bad message: {ex.Message}");
		}

		string type = Str(message, "type");
		try
		{
			return type switch
			{
				"hello" => Init(),
				"chooseTopic" => ChooseTopic(Str(message, "topicId")),
				"videoFailed" => VideoFailed(Str(message, "videoId"), message["code"]?.ToString() ?? ""),
				"videoWatched" => VideoWatched(Str(message, "videoId")),
				"startQuizOffline" => StartQuizOffline(),
				"retryQuiz" => RetryQuiz(),
				"submit" => Submit(message["answers"] as JsonArray),
				"finish" => Finish(),
				"pin" => Pin(Str(message, "pin")),
				"log" => LogFromPage(Str(message, "message")),
				_ => Error($"Unknown message type '{type}'."),
			};
		}
		catch (QuizException ex)
		{
			_log($"Refused {type}: {ex.Message}");
			return Error(ex.Message);
		}
	}

	private string Init()
	{
		var topics = new JsonArray();
		if (_content is not null)
		{
			foreach (Topic topic in _content.Topics)
			{
				topics.Add(new JsonObject
				{
					["id"] = topic.Id,
					["title"] = Localized(topic.Title, topic.Id),
					["blurb"] = Localized(topic.Blurb, ""),
					["icon"] = topic.Icon,
					["color"] = topic.Color,
					["videos"] = topic.Videos.Count,
					["videosSeen"] = topic.Videos.Count(v => _state.History.Contains(v.Id)),
				});
			}
		}

		var reply = new JsonObject
		{
			["type"] = "init",
			["language"] = _config.Language,
			["captions"] = _config.Captions,
			["allowSlowerPlayback"] = _config.AllowSlowerPlayback,
			["onFail"] = _config.OnFail,
			["passPercent"] = _config.PassPercent,
			["questionsPerQuiz"] = _config.QuestionsPerQuiz,
			["pinConfigured"] = PinConfigured,
			["topics"] = topics,
		};
		if (_fatal is not null)
		{
			reply["fatal"] = _fatal;
		}

		return reply.ToJsonString(Json.Compact);
	}

	private string ChooseTopic(string topicId)
	{
		Topic topic = _content?.Topics.FirstOrDefault(t => t.Id == topicId)
			?? throw new QuizException($"There is no topic '{topicId}'.");
		_topic = topic;
		_failedVideos.Clear();
		Video? video = VideoPicker.Pick(topic, _state.History, _random);
		return video is null ? NoVideo() : StartVideo(video);
	}

	private string VideoFailed(string videoId, string code)
	{
		Video current = RequireVideo(videoId);
		_log($"Video {current.Id} ({current.YoutubeId}) could not play: {code}");
		if (code is "offline" or "timeout")
		{
			// YouTube itself could not be reached: every other video would fail the same way, one slow try at a time.
			return NoVideo();
		}

		_failedVideos.Add(current.Id);
		Video? next = VideoPicker.Pick(_topic!, _state.History, _random, _failedVideos);
		return next is null ? NoVideo() : StartVideo(next);
	}

	private string StartVideo(Video video)
	{
		_video = video;
		_watched = false;
		_offlineQuizAllowed = false;
		_asked = null;
		_lastResult = null;
		_attempt = 0;
		return new JsonObject
		{
			["type"] = "lesson",
			["topicId"] = _topic!.Id,
			["video"] = new JsonObject
			{
				["id"] = video.Id,
				["youtubeId"] = video.YoutubeId,
				["title"] = video.Title,
				["channel"] = video.Channel,
				["seconds"] = video.Seconds,
			},
		}.ToJsonString(Json.Compact);
	}

	private string NoVideo()
	{
		// Without internet no video plays. Either the child may still try the quiz, or a parent decides.
		_offlineQuizAllowed = _config.OfflineFallback == OfflineModes.Quiz && _video is not null;
		_watched = false;
		_asked = null;
		return new JsonObject { ["type"] = "noVideo", ["canTakeQuiz"] = _offlineQuizAllowed }.ToJsonString(Json.Compact);
	}

	private string VideoWatched(string videoId)
	{
		Video video = RequireVideo(videoId);
		_watched = true;
		VideoPicker.Remember(_state, video.Id);
		Save();
		return NewQuiz();
	}

	private string StartQuizOffline()
	{
		if (!_offlineQuizAllowed)
		{
			throw new QuizException("The quiz without the video is not allowed now.");
		}

		return NewQuiz();
	}

	private string RetryQuiz()
	{
		bool mayRetry = _lastResult is { Passed: false } && (_config.OnFail == FailModes.Retry || _offlineQuizAllowed);
		if (!mayRetry)
		{
			throw new QuizException("Watch the video again first.");
		}

		return NewQuiz();
	}

	private string NewQuiz()
	{
		Video video = _video ?? throw new QuizException("No video has been chosen.");
		int count = Math.Min(_config.QuestionsPerQuiz, video.Questions.Count);
		List<Question> pool = video.Questions.ToList();
		for (int i = 0; i < count; i++)
		{
			int j = _random.Next(i, pool.Count);
			(pool[i], pool[j]) = (pool[j], pool[i]);
		}

		List<Question> chosen = pool.Take(count).ToList();
		_asked = chosen.Select(q => q.Id).ToList();
		_attempt++;

		var questions = new JsonArray();
		foreach (Question q in chosen)
		{
			questions.Add(new JsonObject
			{
				["id"] = q.Id,
				["text"] = q.Text,
				["options"] = new JsonArray(q.Options.Select(o => (JsonNode?)JsonValue.Create(o)).ToArray()),
			});
		}

		return new JsonObject
		{
			["type"] = "quiz",
			["videoId"] = video.Id,
			["attempt"] = _attempt,
			["required"] = Grader.RequiredCorrect(count, _config.PassPercent),
			["questions"] = questions,
		}.ToJsonString(Json.Compact);
	}

	private string Submit(JsonArray? answersNode)
	{
		if (_video is null || _asked is null)
		{
			throw new QuizException("There is no quiz to hand in.");
		}

		if (!_watched && !_offlineQuizAllowed)
		{
			throw new QuizException("The video has not been watched.");
		}

		var answers = new List<SubmittedAnswer>();
		foreach (JsonNode? node in answersNode ?? throw new QuizException("No answers."))
		{
			if (node is not JsonObject answer || answer["option"] is not JsonValue optionValue || !optionValue.TryGetValue(out int option))
			{
				throw new QuizException("An answer is malformed.");
			}

			answers.Add(new SubmittedAnswer(Str(answer, "questionId"), option));
		}

		GradeResult result = Grader.Grade(_video, _asked, answers, _config.PassPercent);
		_asked = null;
		_lastResult = result;
		_log($"Quiz on {_video.Id}, attempt {_attempt}: {result.Correct}/{result.Total} ({(result.Passed ? "passed" : "failed")})");

		var reply = new JsonObject
		{
			["type"] = "result",
			["correct"] = result.Correct,
			["total"] = result.Total,
			["required"] = result.Required,
			["passed"] = result.Passed,
		};

		if (result.Passed)
		{
			_passed = true;

			// Only after passing does the page learn the right answers, to show what was missed.
			var review = new JsonArray();
			foreach (ReviewItem item in result.Review)
			{
				review.Add(new JsonObject
				{
					["questionId"] = item.QuestionId,
					["chosen"] = item.Chosen,
					["correctOption"] = item.CorrectOption,
					["isCorrect"] = item.IsCorrect,
				});
			}

			reply["review"] = review;
		}
		else
		{
			// Which questions were wrong, but not the right answers: the next quiz may ask them again.
			reply["wrongQuestionIds"] = new JsonArray(result.Review.Where(r => !r.IsCorrect)
				.Select(r => (JsonNode?)JsonValue.Create(r.QuestionId)).ToArray());
			bool mustRewatch = _config.OnFail == FailModes.Rewatch && !_offlineQuizAllowed;
			if (mustRewatch)
			{
				_watched = false;
			}

			reply["next"] = mustRewatch ? "rewatch" : "retry";
		}

		return reply.ToJsonString(Json.Compact);
	}

	private string? Finish()
	{
		if (!_passed)
		{
			throw new QuizException("The quiz has not been passed.");
		}

		Unlock(passedQuiz: true);
		return null;
	}

	private string Pin(string pin)
	{
		if (!PinConfigured)
		{
			return new JsonObject { ["type"] = "pinResult", ["ok"] = false, ["notConfigured"] = true }.ToJsonString(Json.Compact);
		}

		int wait = _pinGuard.SecondsToWait();
		if (wait > 0)
		{
			return new JsonObject { ["type"] = "pinResult", ["ok"] = false, ["wait"] = wait }.ToJsonString(Json.Compact);
		}

		if (PinHasher.Verify(pin, _config.ParentPin))
		{
			_pinGuard.RecordSuccess();
			_log("Unlocked with the parent PIN.");
			Unlock(passedQuiz: false);
			return new JsonObject { ["type"] = "pinResult", ["ok"] = true }.ToJsonString(Json.Compact);
		}

		_pinGuard.RecordFailure();
		_log("Wrong parent PIN.");
		return new JsonObject { ["type"] = "pinResult", ["ok"] = false, ["wait"] = _pinGuard.SecondsToWait() }.ToJsonString(Json.Compact);
	}

	private string? LogFromPage(string text)
	{
		_log("page: " + (text.Length > 500 ? text[..500] : text));
		return null;
	}

	private void Unlock(bool passedQuiz)
	{
		if (IsUnlocked)
		{
			return;
		}

		Gate.MarkUnlocked(_state, DateOnly.FromDateTime(_clock()), _sessionKey, passedQuiz);
		Save();
		IsUnlocked = true;
		UnlockRequested?.Invoke();
	}

	private void Save()
	{
		try
		{
			_saveState(_state);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_log($"Could not save the state: {ex.Message}");
		}
	}

	private Video RequireVideo(string videoId)
	{
		if (_video is null || _video.Id != videoId)
		{
			throw new QuizException($"Video '{videoId}' is not the current video.");
		}

		return _video;
	}

	private string Localized(Dictionary<string, string> texts, string fallback) =>
		texts.TryGetValue(_config.Language, out string? text) ? text
		: texts.TryGetValue("en", out string? english) ? english
		: fallback;

	private static string Str(JsonObject message, string key) =>
		message[key] is JsonValue value && value.TryGetValue(out string? text) ? text : "";

	private static string Error(string message) =>
		new JsonObject { ["type"] = "error", ["message"] = message }.ToJsonString(Json.Compact);
}
