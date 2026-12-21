using LearnLock.Core;

// Usage: LearnLock.Harness <defaults dir> <pin> [language] [offlineFallback]
// Reads one message per line on stdin, writes "reply <json>" lines and "unlocked" on stdout.
string dir = args[0];
LoadResult<AppConfig> config = Storage.LoadConfig(Path.Combine(dir, "config.json"));
if (!config.Ok)
{
	Console.Error.WriteLine(string.Join("\n", config.Errors));
	return 1;
}

config.Value!.ParentPin = PinHasher.Create(args[1], iterations: 1000);
if (args.Length > 2)
{
	config.Value.Language = args[2];
}

if (args.Length > 3)
{
	config.Value.OfflineFallback = args[3];
}

LoadResult<LessonContent> content = Storage.LoadContent(Path.Combine(dir, "content.json"), config.Value.QuestionsPerQuiz);
var controller = new LockController(config.Value, content.Value, content.Errors, new LockState(), new Random(7),
	() => DateTime.Now, "harness", _ => { }, line => Console.Error.WriteLine("log: " + line));
controller.UnlockRequested += () => Console.WriteLine("unlocked");

string? message;
while ((message = Console.ReadLine()) is not null)
{
	string? reply = controller.Handle(message);
	Console.WriteLine(reply is null ? "noreply" : "reply " + reply);
}

return 0;
