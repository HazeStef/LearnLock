namespace LearnLock.Core;

public sealed record SubmittedAnswer(string QuestionId, int Option);

public sealed record ReviewItem(string QuestionId, int Chosen, int CorrectOption, bool IsCorrect);

public sealed record GradeResult(int Correct, int Total, int Required, bool Passed, IReadOnlyList<ReviewItem> Review);

public sealed class QuizException : Exception
{
	public QuizException(string message) : base(message)
	{
	}
}

public static class Grader
{
	/// <summary>Correct answers needed, rounded up: 70 % of 10 is 7; 70 % of 12 is 9 (8.4 rounded up).</summary>
	public static int RequiredCorrect(int total, int passPercent)
	{
		if (total <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(total));
		}

		return (total * Math.Clamp(passPercent, 0, 100) + 99) / 100;
	}

	/// <summary>Grades exactly the questions that were handed out; anything else is refused.</summary>
	public static GradeResult Grade(Video video, IReadOnlyList<string> askedQuestionIds, IReadOnlyList<SubmittedAnswer> answers, int passPercent)
	{
		if (answers.Count != askedQuestionIds.Count)
		{
			throw new QuizException($"Expected {askedQuestionIds.Count} answers, got {answers.Count}.");
		}

		var asked = new HashSet<string>(askedQuestionIds, StringComparer.Ordinal);
		var seen = new HashSet<string>(StringComparer.Ordinal);
		var byId = video.Questions.ToDictionary(q => q.Id, StringComparer.Ordinal);
		var review = new List<ReviewItem>(answers.Count);

		foreach (SubmittedAnswer answer in answers)
		{
			if (answer.QuestionId is null || !asked.Contains(answer.QuestionId))
			{
				throw new QuizException($"Question '{answer.QuestionId}' was not part of this quiz.");
			}

			if (!seen.Add(answer.QuestionId))
			{
				throw new QuizException($"Question '{answer.QuestionId}' was answered twice.");
			}

			Question question = byId[answer.QuestionId];
			if (answer.Option < 0 || answer.Option >= question.Options.Count)
			{
				throw new QuizException($"Question '{answer.QuestionId}' has no option {answer.Option}.");
			}

			review.Add(new ReviewItem(question.Id, answer.Option, question.Answer, answer.Option == question.Answer));
		}

		int correct = review.Count(r => r.IsCorrect);
		int required = RequiredCorrect(answers.Count, passPercent);
		return new GradeResult(correct, answers.Count, required, correct >= required, review);
	}
}
