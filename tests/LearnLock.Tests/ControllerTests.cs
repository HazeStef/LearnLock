using System.Text.Json.Nodes;
using LearnLock.Core;

namespace LearnLock.Tests;

public class ControllerTests
{
	private sealed class Rig
	{
		public readonly LessonContent Content = Storage.LoadContent(Path.Combine(AppContext.BaseDirectory, "defaults", "content.json"), 10).Value!;
		public readonly LockState State = new();
		public readonly List<string> Log = new();
		public DateTime Now = new(2026, 11, 25, 15, 0, 0);
		public int Saves;
		public int Unlocks;
		public LockController Controller = null!;

		public Rig(Action<AppConfig>? configure = null, LessonContent? content = null, IReadOnlyList<string>? contentErrors = null)
		{
			var config = new AppConfig { ParentPin = PinHasher.Create("2468", iterations: 1000) };
			configure?.Invoke(config);
			Controller = new LockController(config, content ?? Content, contentErrors ?? Array.Empty<string>(), State,
				new Random(42), () => Now, "wts:123", _ => Saves++, Log.Add);
			Controller.UnlockRequested += () => Unlocks++;
		}

		public JsonObject Send(object message)
		{
			string? reply = Controller.Handle(System.Text.Json.JsonSerializer.Serialize(message));
			return reply is null ? new JsonObject { ["type"] = "none" } : (JsonObject)JsonNode.Parse(reply)!;
		}

		public Question Find(string videoId, string questionId) =>
			Content.Topics.SelectMany(t => t.Videos).Single(v => v.Id == videoId).Questions.Single(q => q.Id == questionId);

		/// <summary>Answers the quiz with exactly <paramref name="correct"/> right answers.</summary>
		public JsonObject Answer(JsonObject quiz, int correct)
		{
			string videoId = (string)quiz["videoId"]!;
			var answers = quiz["questions"]!.AsArray().Select((node, i) =>
			{
				Question q = Find(videoId, (string)node!["id"]!);
				return new { questionId = q.Id, option = i < correct ? q.Answer : (q.Answer + 1) % q.Options.Count };
			}).ToArray();
			return Send(new { type = "submit", answers });
		}
	}

	private static string Type(JsonObject reply) => (string)reply["type"]!;

	[Fact]
	public void InitListsTheTopicsInTheConfiguredLanguage()
	{
		var rig = new Rig(c => c.Language = "da");
		JsonObject init = rig.Send(new { type = "hello" });
		Assert.Equal("init", Type(init));
		Assert.Equal(3, init["topics"]!.AsArray().Count);
		Assert.Equal("Kunstig intelligens", (string)init["topics"]![0]!["title"]!);
		Assert.True((bool)init["pinConfigured"]!);
		Assert.Null(init["fatal"]);
	}

	[Fact]
	public void TheAnswersNeverReachThePageBeforeGrading()
	{
		var rig = new Rig();
		rig.Send(new { type = "hello" });
		JsonObject lesson = rig.Send(new { type = "chooseTopic", topicId = "ai" });
		JsonObject quiz = rig.Send(new { type = "videoWatched", videoId = (string)lesson["video"]!["id"]! });
		Assert.Equal("quiz", Type(quiz));
		Assert.Equal(new[] { "type", "videoId", "attempt", "required", "questions" }, quiz.Select(p => p.Key));
		Assert.All(quiz["questions"]!.AsArray(), q => Assert.Equal(new[] { "id", "text", "options" }, q!.AsObject().Select(p => p.Key)));
	}

	[Fact]
	public void HappyPathUnlocksAfterSevenOfTen()
	{
		var rig = new Rig();
		JsonObject lesson = rig.Send(new { type = "chooseTopic", topicId = "space" });
		Assert.Equal("lesson", Type(lesson));
		string videoId = (string)lesson["video"]!["id"]!;

		JsonObject quiz = rig.Send(new { type = "videoWatched", videoId });
		Assert.Equal(10, quiz["questions"]!.AsArray().Count);
		Assert.Equal(7, (int)quiz["required"]!);
		Assert.Equal(new[] { videoId }, rig.State.History);

		JsonObject result = rig.Answer(quiz, 7);
		Assert.True((bool)result["passed"]!);
		Assert.Equal(10, result["review"]!.AsArray().Count);
		Assert.Equal(0, rig.Unlocks);

		rig.Send(new { type = "finish" });
		Assert.Equal(1, rig.Unlocks);
		Assert.True(rig.Controller.IsUnlocked);
		Assert.Equal("wts:123", rig.State.UnlockedSessionKey);
		Assert.Equal("2026-11-25", rig.State.LastPassedDate);
	}

	[Fact]
	public void FailingMeansWatchingAgainBeforeANewQuiz()
	{
		var rig = new Rig();
		string videoId = (string)rig.Send(new { type = "chooseTopic", topicId = "body" })["video"]!["id"]!;
		JsonObject quiz = rig.Send(new { type = "videoWatched", videoId });

		JsonObject result = rig.Answer(quiz, 6);
		Assert.False((bool)result["passed"]!);
		Assert.Null(result["review"]);
		Assert.Equal(4, result["wrongQuestionIds"]!.AsArray().Count);
		Assert.Equal("rewatch", (string)result["next"]!);

		Assert.Equal("error", Type(rig.Send(new { type = "retryQuiz" })));
		Assert.Equal("error", Type(rig.Send(new { type = "finish" })));
		Assert.Equal(0, rig.Unlocks);

		JsonObject second = rig.Send(new { type = "videoWatched", videoId });
		Assert.Equal(2, (int)second["attempt"]!);
		rig.Answer(second, 10);
		rig.Send(new { type = "finish" });
		Assert.Equal(1, rig.Unlocks);
	}

	[Fact]
	public void RetryModeGivesANewQuizStraightAway()
	{
		var rig = new Rig(c => c.OnFail = FailModes.Retry);
		string videoId = (string)rig.Send(new { type = "chooseTopic", topicId = "ai" })["video"]!["id"]!;
		JsonObject result = rig.Answer(rig.Send(new { type = "videoWatched", videoId }), 0);
		Assert.Equal("retry", (string)result["next"]!);
		JsonObject again = rig.Send(new { type = "retryQuiz" });
		Assert.Equal("quiz", Type(again));
	}

	[Fact]
	public void AQuizCanBeHandedInOnlyOnce()
	{
		var rig = new Rig();
		string videoId = (string)rig.Send(new { type = "chooseTopic", topicId = "ai" })["video"]!["id"]!;
		JsonObject quiz = rig.Send(new { type = "videoWatched", videoId });
		rig.Answer(quiz, 2);
		Assert.Equal("error", Type(rig.Answer(quiz, 10)));
	}

	[Fact]
	public void NoQuizWithoutTheVideo()
	{
		var rig = new Rig();
		rig.Send(new { type = "chooseTopic", topicId = "ai" });
		Assert.Equal("error", Type(rig.Send(new { type = "startQuizOffline" })));
		Assert.Equal("error", Type(rig.Send(new { type = "submit", answers = Array.Empty<object>() })));
		Assert.Equal("error", Type(rig.Send(new { type = "videoWatched", videoId = "some-other-video" })));
	}

	[Fact]
	public void ABrokenVideoIsReplacedByAnotherOneFromTheSameTopic()
	{
		var rig = new Rig();
		JsonObject first = rig.Send(new { type = "chooseTopic", topicId = "ai" });
		string firstId = (string)first["video"]!["id"]!;
		JsonObject second = rig.Send(new { type = "videoFailed", videoId = firstId, code = 150 });
		Assert.Equal("lesson", Type(second));
		Assert.NotEqual(firstId, (string)second["video"]!["id"]!);
		Assert.Contains(rig.Log, line => line.Contains(firstId) && line.Contains("150"));
	}

	[Fact]
	public void WithoutInternetTheQuizMayBeTakenWhenAllowed()
	{
		var rig = new Rig();
		JsonObject lesson = rig.Send(new { type = "chooseTopic", topicId = "ai" });
		JsonObject none = rig.Send(new { type = "videoFailed", videoId = (string)lesson["video"]!["id"]!, code = "offline" });
		Assert.Equal("noVideo", Type(none));
		Assert.True((bool)none["canTakeQuiz"]!);

		JsonObject quiz = rig.Send(new { type = "startQuizOffline" });
		Assert.Equal("quiz", Type(quiz));
		JsonObject failed = rig.Answer(quiz, 3);
		Assert.Equal("retry", (string)failed["next"]!);
		rig.Answer(rig.Send(new { type = "retryQuiz" }), 9);
		rig.Send(new { type = "finish" });
		Assert.Equal(1, rig.Unlocks);
	}

	[Fact]
	public void WhenEveryVideoOfTheTopicIsRefusedTheChildIsTold()
	{
		var rig = new Rig();
		var tried = new HashSet<string>();
		JsonObject reply = rig.Send(new { type = "chooseTopic", topicId = "space" });
		while (Type(reply) == "lesson")
		{
			string id = (string)reply["video"]!["id"]!;
			Assert.True(tried.Add(id), "no video is tried twice");
			reply = rig.Send(new { type = "videoFailed", videoId = id, code = 150 });
		}

		Assert.Equal("noVideo", Type(reply));
		Assert.Equal(rig.Content.Topics.Single(t => t.Id == "space").Videos.Count, tried.Count);
	}

	[Fact]
	public void TheTopicCardsCountWatchedVideos()
	{
		var rig = new Rig();
		string videoId = (string)rig.Send(new { type = "chooseTopic", topicId = "ai" })["video"]!["id"]!;
		rig.Send(new { type = "videoWatched", videoId });
		rig.Send(new { type = "videoWatched", videoId });
		JsonNode ai = rig.Send(new { type = "hello" })["topics"]![0]!;
		Assert.Equal(6, (int)ai["videos"]!);
		Assert.Equal(1, (int)ai["videosSeen"]!);
	}

	[Fact]
	public void WithoutInternetInPinModeOnlyAParentHelps()
	{
		var rig = new Rig(c => c.OfflineFallback = OfflineModes.Pin);
		JsonObject lesson = rig.Send(new { type = "chooseTopic", topicId = "ai" });
		JsonObject none = rig.Send(new { type = "videoFailed", videoId = (string)lesson["video"]!["id"]!, code = "offline" });
		Assert.False((bool)none["canTakeQuiz"]!);
		Assert.Equal("error", Type(rig.Send(new { type = "startQuizOffline" })));
	}

	[Fact]
	public void ParentPinUnlocksAndWrongPinsAreThrottled()
	{
		var rig = new Rig();
		for (int i = 0; i < 2; i++)
		{
			JsonObject wrong = rig.Send(new { type = "pin", pin = "0000" });
			Assert.False((bool)wrong["ok"]!);
			Assert.Equal(0, (int)wrong["wait"]!);
		}

		Assert.Equal(30, (int)rig.Send(new { type = "pin", pin = "0000" })["wait"]!);

		JsonObject blocked = rig.Send(new { type = "pin", pin = "2468" });
		Assert.False((bool)blocked["ok"]!);
		Assert.Equal(0, rig.Unlocks);

		rig.Now = rig.Now.AddSeconds(31);
		Assert.True((bool)rig.Send(new { type = "pin", pin = "2468" })["ok"]!);
		Assert.Equal(1, rig.Unlocks);
		Assert.Equal("wts:123", rig.State.UnlockedSessionKey);
		Assert.Null(rig.State.LastPassedDate);
	}

	[Fact]
	public void BrokenLessonsShowAnErrorButTheParentCanStillUnlock()
	{
		var rig = new Rig(content: new LessonContent(), contentErrors: new[] { "content.json is not valid JSON." });
		JsonObject init = rig.Send(new { type = "hello" });
		Assert.Contains("not valid JSON", (string)init["fatal"]!);
		Assert.Empty(init["topics"]!.AsArray());
		Assert.False(rig.Controller.MustFailOpen);
		Assert.Equal("error", Type(rig.Send(new { type = "chooseTopic", topicId = "ai" })));
		Assert.True((bool)rig.Send(new { type = "pin", pin = "2468" })["ok"]!);
	}

	[Fact]
	public void BrokenLessonsWithoutAPinMustNotLockAnyoneOut()
	{
		var rig = new Rig(c => c.ParentPin = null, new LessonContent(), new[] { "missing" });
		Assert.True(rig.Controller.MustFailOpen);
		Assert.True((bool)rig.Send(new { type = "pin", pin = "2468" })["notConfigured"]!);
	}

	[Fact]
	public void GarbageMessagesAreRefusedPolitely()
	{
		var rig = new Rig();
		Assert.Equal("error", Type((JsonObject)JsonNode.Parse(rig.Controller.Handle("not json")!)!));
		Assert.Equal("error", Type((JsonObject)JsonNode.Parse(rig.Controller.Handle("[1,2]")!)!));
		Assert.Equal("error", Type(rig.Send(new { type = "explode" })));
		Assert.Equal("error", Type(rig.Send(new { type = "chooseTopic", topicId = "nope" })));
		string videoId = (string)rig.Send(new { type = "chooseTopic", topicId = "ai" })["video"]!["id"]!;
		rig.Send(new { type = "videoWatched", videoId });
		Assert.Equal("error", Type(rig.Send(new { type = "submit", answers = new object[] { new { questionId = "q01", option = "x" } } })));
	}

	[Fact]
	public void AFreshTopicPicksAVideoNotSeenBefore()
	{
		var rig = new Rig();
		string first = (string)rig.Send(new { type = "chooseTopic", topicId = "body" })["video"]!["id"]!;
		rig.Send(new { type = "videoWatched", videoId = first });
		string second = (string)rig.Send(new { type = "chooseTopic", topicId = "body" })["video"]!["id"]!;
		Assert.NotEqual(first, second);
	}
}
