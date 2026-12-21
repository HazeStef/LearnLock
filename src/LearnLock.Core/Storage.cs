using System.Text.Json;

namespace LearnLock.Core;

public sealed class LoadResult<T>
{
	public T? Value { get; init; }
	public List<string> Errors { get; init; } = new();
	public bool Ok => Value is not null && Errors.Count == 0;
}

public static class Storage
{
	public static LoadResult<AppConfig> LoadConfig(string path)
	{
		LoadResult<AppConfig> read = Read<AppConfig>(path);
		if (read.Value is null)
		{
			return read;
		}

		return new LoadResult<AppConfig> { Value = read.Value, Errors = Validation.CheckConfig(read.Value) };
	}

	public static LoadResult<LessonContent> LoadContent(string path, int questionsPerQuiz)
	{
		LoadResult<LessonContent> read = Read<LessonContent>(path);
		if (read.Value is null)
		{
			return read;
		}

		return new LoadResult<LessonContent> { Value = read.Value, Errors = Validation.CheckContent(read.Value, questionsPerQuiz) };
	}

	/// <summary>A missing or damaged state file just means a fresh start; it never blocks the lesson.</summary>
	public static LockState LoadState(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<LockState>(File.ReadAllText(path), Json.Options) ?? new LockState();
			}
		}
		catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
		{
		}

		return new LockState();
	}

	/// <summary>Writes through a temporary file so a sign-out mid-write cannot leave half a file.</summary>
	public static void SaveState(string path, LockState state)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
		string temp = path + ".tmp";
		File.WriteAllText(temp, JsonSerializer.Serialize(state, Json.Options));
		File.Move(temp, path, overwrite: true);
	}

	private static LoadResult<T> Read<T>(string path) where T : class
	{
		try
		{
			T? value = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json.Options);
			return value is null
				? new LoadResult<T> { Errors = { $"{path} is empty." } }
				: new LoadResult<T> { Value = value };
		}
		catch (FileNotFoundException)
		{
			return new LoadResult<T> { Errors = { $"{path} was not found." } };
		}
		catch (DirectoryNotFoundException)
		{
			return new LoadResult<T> { Errors = { $"{path} was not found." } };
		}
		catch (JsonException ex)
		{
			return new LoadResult<T> { Errors = { $"{path} is not valid JSON: {ex.Message}" } };
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return new LoadResult<T> { Errors = { $"{path} could not be read: {ex.Message}" } };
		}
	}
}
