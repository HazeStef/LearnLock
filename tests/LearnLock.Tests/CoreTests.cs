using LearnLock.Core;

namespace LearnLock.Tests;

public class PinTests
{
	[Fact]
	public void MatchesTheGoldenVectorFromPython()
	{
		// hashlib.pbkdf2_hmac('sha256', b'2468', bytes(range(16)), 1000, 32): the same scheme Set-LearnLockPin.ps1 writes.
		var stored = new PinHash { Salt = "AAECAwQFBgcICQoLDA0ODw==", Hash = "2gr5xCQfRexXAbDy5JD5x5TbjyqsynZsYIGnIdBL4pU=", Iterations = 1000 };
		Assert.True(PinHasher.Verify("2468", stored));
		Assert.False(PinHasher.Verify("2469", stored));
		Assert.Equal(stored.Hash, PinHasher.Create("2468", 1000, Convert.FromBase64String(stored.Salt)).Hash);
	}

	[Fact]
	public void RoundTripsAndRejectsWrongPins()
	{
		PinHash stored = PinHasher.Create("13579", iterations: 1000);
		Assert.True(PinHasher.Verify("13579", stored));
		Assert.False(PinHasher.Verify("1357", stored));
		Assert.False(PinHasher.Verify("", stored));
		Assert.False(PinHasher.Verify(null, stored));
		Assert.False(PinHasher.Verify("13579", null));
	}

	[Fact]
	public void DamagedStoredPinNeverVerifies()
	{
		Assert.False(PinHasher.Verify("1234", new PinHash { Salt = "!!", Hash = "??", Iterations = 1000 }));
		Assert.False(PinHasher.Verify("1234", new PinHash { Salt = "AAAA", Hash = "AAAA", Iterations = 1000 }));
		Assert.False(PinHasher.Verify("1234", new PinHash { Salt = "AAAA", Hash = "AAAA", Iterations = 0 }));
	}

	[Theory]
	[InlineData("1234", true)]
	[InlineData("12345678", true)]
	[InlineData("123", false)]
	[InlineData("123456789", false)]
	[InlineData("12a4", false)]
	[InlineData("١٢٣٤", false)]
	public void OnlyFourToEightAsciiDigitsAreValid(string pin, bool valid) => Assert.Equal(valid, PinHasher.IsValidFormat(pin));

	[Fact]
	public void GuardWaitsAfterThreeFailuresAndDoubles()
	{
		var now = new DateTime(2026, 1, 1, 12, 0, 0);
		var guard = new PinGuard(() => now);
		guard.RecordFailure();
		guard.RecordFailure();
		Assert.Equal(0, guard.SecondsToWait());
		guard.RecordFailure();
		Assert.Equal(30, guard.SecondsToWait());
		now = now.AddSeconds(31);
		Assert.Equal(0, guard.SecondsToWait());
		guard.RecordFailure();
		Assert.Equal(60, guard.SecondsToWait());
		for (int i = 0; i < 10; i++)
		{
			guard.RecordFailure();
		}

		Assert.Equal(300, guard.SecondsToWait());
		guard.RecordSuccess();
		Assert.Equal(0, guard.SecondsToWait());
	}
}

public class GraderTests
{
	private static Video MakeVideo(int questions)
	{
		var video = new Video { Id = "v", YoutubeId = "abcdefghijk", Title = "T", Seconds = 100 };
		for (int i = 0; i < questions; i++)
		{
			video.Questions.Add(new Question { Id = $"q{i}", Text = "?", Options = { "a", "b", "c", "d" }, Answer = i % 4 });
		}

		return video;
	}

	private static List<SubmittedAnswer> Answers(Video video, int correct) =>
		video.Questions.Select((q, i) => new SubmittedAnswer(q.Id, i < correct ? q.Answer : (q.Answer + 1) % 4)).ToList();

	[Theory]
	[InlineData(10, 70, 7)]
	[InlineData(12, 70, 9)]
	[InlineData(10, 100, 10)]
	[InlineData(3, 70, 3)]
	[InlineData(10, 1, 1)]
	public void RequiredCorrectRoundsUp(int total, int percent, int required) =>
		Assert.Equal(required, Grader.RequiredCorrect(total, percent));

	[Fact]
	public void SevenOfTenPassesAndSixFails()
	{
		Video video = MakeVideo(10);
		List<string> asked = video.Questions.Select(q => q.Id).ToList();

		GradeResult seven = Grader.Grade(video, asked, Answers(video, 7), 70);
		Assert.True(seven.Passed);
		Assert.Equal(7, seven.Correct);
		Assert.Equal(7, seven.Required);

		GradeResult six = Grader.Grade(video, asked, Answers(video, 6), 70);
		Assert.False(six.Passed);
		Assert.Equal(4, six.Review.Count(r => !r.IsCorrect));
	}

	[Fact]
	public void RefusesAnythingButTheAskedQuestions()
	{
		Video video = MakeVideo(12);
		List<string> asked = video.Questions.Take(10).Select(q => q.Id).ToList();
		List<SubmittedAnswer> good = asked.Select(id => new SubmittedAnswer(id, 0)).ToList();
		Grader.Grade(video, asked, good, 70);

		Assert.Throws<QuizException>(() => Grader.Grade(video, asked, good.Take(9).ToList(), 70));

		List<SubmittedAnswer> notAsked = good.Take(9).Append(new SubmittedAnswer("q11", 0)).ToList();
		Assert.Throws<QuizException>(() => Grader.Grade(video, asked, notAsked, 70));

		List<SubmittedAnswer> twice = good.Take(9).Append(good[0]).ToList();
		Assert.Throws<QuizException>(() => Grader.Grade(video, asked, twice, 70));

		List<SubmittedAnswer> badOption = good.Take(9).Append(new SubmittedAnswer(asked[9], 4)).ToList();
		Assert.Throws<QuizException>(() => Grader.Grade(video, asked, badOption, 70));
	}
}

public class ShippedFilesTests
{
	private static string DefaultsFile(string name) => Path.Combine(AppContext.BaseDirectory, "defaults", name);

	[Fact]
	public void DefaultConfigIsValidAndAsAgreed()
	{
		LoadResult<AppConfig> config = Storage.LoadConfig(DefaultsFile("config.json"));
		Assert.True(config.Ok, string.Join("\n", config.Errors));
		Assert.Equal(10, config.Value!.QuestionsPerQuiz);
		Assert.Equal(70, config.Value.PassPercent);
		Assert.Null(config.Value.ParentPin);
	}

	[Fact]
	public void DefaultContentIsValid()
	{
		LoadResult<LessonContent> content = Storage.LoadContent(DefaultsFile("content.json"), 10);
		Assert.True(content.Ok, string.Join("\n", content.Errors));
	}

	[Fact]
	public void DefaultContentHasThreeTopicsIncludingAi()
	{
		LessonContent content = Storage.LoadContent(DefaultsFile("content.json"), 10).Value!;
		Assert.Equal(new[] { "ai", "space", "body" }, content.Topics.Select(t => t.Id));
		Assert.All(content.Topics, t => Assert.True(t.Videos.Count >= 6, $"{t.Id} should have at least six videos"));
		Assert.True(content.Topics.Sum(t => t.Videos.Count) >= 16);
	}

	[Fact]
	public void NoVideoWithAStrobeWarningIsUsed()
	{
		// TED warns of strobing light at 1:52 in this one, and a child in the lock cannot skip past it.
		LessonContent content = Storage.LoadContent(DefaultsFile("content.json"), 10).Value!;
		Assert.DoesNotContain(content.Topics.SelectMany(t => t.Videos), v => v.YoutubeId == "0yCJMt9Mx9c");
		Assert.Equal(content.Topics.Sum(t => t.Videos.Count), content.Topics.SelectMany(t => t.Videos).Select(v => v.YoutubeId).Distinct().Count());
	}

	[Fact]
	public void GuessingByLengthOrPlaceDoesNotPass()
	{
		LessonContent content = Storage.LoadContent(DefaultsFile("content.json"), 10).Value!;
		foreach (Video video in content.Topics.SelectMany(t => t.Videos))
		{
			Assert.Equal(12, video.Questions.Count);
			int longest = video.Questions.Count(q => q.Options.Select((o, i) => (o.Length, i)).Max().i == q.Answer);
			Assert.True(longest <= 8, $"{video.Id}: the longest answer is right {longest} times of 12");
		}
	}

	[Fact]
	public void QuestionsAreShortEnoughToReadAndOptionsAreNotGivenAwayByLength()
	{
		LessonContent content = Storage.LoadContent(DefaultsFile("content.json"), 10).Value!;
		foreach (Question q in content.Topics.SelectMany(t => t.Videos).SelectMany(v => v.Questions))
		{
			Assert.True(q.Text.Length <= 140, $"Too long for a 9-year-old: {q.Text}");
			Assert.Equal(4, q.Options.Count);
		}
	}
}

public class ValidationTests
{
	[Fact]
	public void CatchesTheUsualHandEditingMistakes()
	{
		var content = new LessonContent
		{
			Topics =
			{
				new Topic
				{
					Id = "Space Stuff", Title = { ["en"] = "Space" }, Color = "blue",
					Videos =
					{
						new Video
						{
							Id = "v1", YoutubeId = "https://youtu.be/x", Title = "V", Seconds = 10,
							Questions = { new Question { Id = "q1", Text = "?", Options = { "a", "A" }, Answer = 2 } },
						},
					},
				},
			},
		};

		string all = string.Join("\n", Validation.CheckContent(content, 10));
		Assert.Contains("id must be lower-case", all);
		Assert.Contains("title is missing for language 'da'", all);
		Assert.Contains("color must look like", all);
		Assert.Contains("youtubeId must be the 11 characters", all);
		Assert.Contains("seconds", all);
		Assert.Contains("needs at least 10", all);
		Assert.Contains("two options are the same", all);
		Assert.Contains("answer must be the number", all);
	}

	[Fact]
	public void BadConfigValuesAreReported()
	{
		var config = new AppConfig { Language = "de", Frequency = "daily", QuestionsPerQuiz = 0, PassPercent = 120, OnFail = "x", OfflineFallback = "y" };
		Assert.Equal(6, Validation.CheckConfig(config).Count);
	}

	[Fact]
	public void BrokenJsonIsAnErrorNotACrash()
	{
		string path = Path.Combine(Path.GetTempPath(), $"learnlock-{Guid.NewGuid():N}.json");
		File.WriteAllText(path, "{ \"language\": ");
		try
		{
			LoadResult<AppConfig> result = Storage.LoadConfig(path);
			Assert.False(result.Ok);
			Assert.Contains("not valid JSON", result.Errors[0]);
			Assert.False(Storage.LoadConfig(path + ".missing").Ok);
		}
		finally
		{
			File.Delete(path);
		}
	}
}

public class GateAndStateTests
{
	private static readonly DateOnly Today = new(2026, 11, 25);

	[Fact]
	public void EveryLogonLocksEachNewSignInButNotTheRelaunchInTheSameOne()
	{
		var config = new AppConfig();
		var state = new LockState();
		Assert.True(Gate.ShouldLock(config, state, Today, "wts:1"));
		Gate.MarkUnlocked(state, Today, "wts:1", passedQuiz: true);
		Assert.False(Gate.ShouldLock(config, state, Today, "wts:1"));
		Assert.True(Gate.ShouldLock(config, state, Today, "wts:2"));
	}

	[Fact]
	public void OncePerDayNeedsAPassedQuizThatDay()
	{
		var config = new AppConfig { Frequency = Frequencies.OncePerDay };
		var state = new LockState();
		Gate.MarkUnlocked(state, Today, "wts:1", passedQuiz: false);
		Assert.True(Gate.ShouldLock(config, state, Today, "wts:2"), "a parent unlock is not a passed lesson");
		Gate.MarkUnlocked(state, Today, "wts:2", passedQuiz: true);
		Assert.False(Gate.ShouldLock(config, state, Today, "wts:3"));
		Assert.True(Gate.ShouldLock(config, state, Today.AddDays(1), "wts:4"));
	}

	[Fact]
	public void EmptySessionKeyNeverCountsAsUnlocked()
	{
		var state = new LockState { UnlockedSessionKey = "" };
		Assert.True(Gate.ShouldLock(new AppConfig(), state, Today, ""));
	}

	[Fact]
	public void PickerPrefersVideosNotSeenRecently()
	{
		var topic = new Topic { Videos = { new Video { Id = "a" }, new Video { Id = "b" }, new Video { Id = "c" } } };
		var random = new Random(1);
		Assert.Equal("c", VideoPicker.Pick(topic, new[] { "a", "b" }, random)!.Id);
		Assert.Equal("a", VideoPicker.Pick(topic, new[] { "a", "b", "c" }, random)!.Id);
		Assert.Equal("b", VideoPicker.Pick(topic, new[] { "b", "c", "a" }, random, new HashSet<string> { "c" })!.Id);
		Assert.Null(VideoPicker.Pick(topic, Array.Empty<string>(), random, new HashSet<string> { "a", "b", "c" }));
	}

	[Fact]
	public void HistoryIsCapped()
	{
		var state = new LockState();
		for (int i = 0; i < VideoPicker.HistoryLimit + 5; i++)
		{
			VideoPicker.Remember(state, $"v{i}");
		}

		Assert.Equal(VideoPicker.HistoryLimit, state.History.Count);
		Assert.Equal($"v{VideoPicker.HistoryLimit + 4}", state.History[^1]);
	}

	[Fact]
	public void StateSurvivesARoundTripAndADamagedFile()
	{
		string path = Path.Combine(Path.GetTempPath(), $"learnlock-{Guid.NewGuid():N}", "state.json");
		try
		{
			Storage.SaveState(path, new LockState { LastPassedDate = "2026-11-25", UnlockedSessionKey = "wts:9", History = { "x" } });
			LockState back = Storage.LoadState(path);
			Assert.Equal("wts:9", back.UnlockedSessionKey);
			Assert.Equal(new[] { "x" }, back.History);

			File.WriteAllText(path, "garbage");
			Assert.Empty(Storage.LoadState(path).History);
		}
		finally
		{
			Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
		}
	}
}
