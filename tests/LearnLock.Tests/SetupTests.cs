using System.Xml;
using LearnLock.Core;

namespace LearnLock.Tests;

public class SetupTests
{
	private static readonly LocalAccount Emma = new("Emma", @"PC\Emma", "S-1-5-21-1-2-3-1001", false, false);
	private static readonly LocalAccount Oliver = new("Oliver", @"PC\Oliver", "S-1-5-21-1-2-3-1002", false, false);

	[Fact]
	public void OffersOnlyRealChildAccounts()
	{
		var all = new[]
		{
			Oliver,
			Emma,
			new LocalAccount("Mor", @"PC\Mor", "S-1-5-21-1-2-3-1000", true, false),
			new LocalAccount("Administrator", @"PC\Administrator", "S-1-5-21-1-2-3-500", true, true),
			new LocalAccount("Admin2", @"PC\Admin2", "S-1-5-21-1-2-3-500", true, false),
			new LocalAccount("Gæst", @"PC\Gæst", "S-1-5-21-1-2-3-501", false, false),
			new LocalAccount("WDAGUtilityAccount", @"PC\WDAGUtilityAccount", "S-1-5-21-1-2-3-504", false, false),
			new LocalAccount("Old", @"PC\Old", "S-1-5-21-1-2-3-1003", false, true),
		};

		List<LocalAccount> offered = SetupPlanner.Offerable(all, currentUserSid: "S-1-5-21-1-2-3-1000");
		Assert.Equal(new[] { "Emma", "Oliver" }, offered.Select(a => a.Name));
	}

	[Fact]
	public void TaskXmlIsWellFormedAndRunsTheLockAsTheChild()
	{
		var tricky = Emma with { Account = @"PC\Emma & <Co>" };
		var doc = new XmlDocument();
		doc.LoadXml(SetupPlanner.TaskXml(tricky, @"C:\Program Files\LearnLock\LearnLock.exe", 1));
		var ns = new XmlNamespaceManager(doc.NameTable);
		ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");
		string Text(string xpath) => doc.SelectSingleNode(xpath, ns)!.InnerText;

		Assert.Equal(@"PC\Emma & <Co>", Text("//t:LogonTrigger/t:UserId"));
		Assert.Equal("S-1-5-21-1-2-3-1001", Text("//t:Principal/t:UserId"));
		Assert.Equal("InteractiveToken", Text("//t:Principal/t:LogonType"));
		Assert.Equal("LeastPrivilege", Text("//t:Principal/t:RunLevel"));
		Assert.Equal("PT1M", Text("//t:Repetition/t:Interval"));
		Assert.Equal("IgnoreNew", Text("//t:MultipleInstancesPolicy"));
		Assert.Equal("false", Text("//t:DisallowStartIfOnBatteries"));
		Assert.Equal("PT0S", Text("//t:ExecutionTimeLimit"));
		Assert.Equal("\"C:\\Program Files\\LearnLock\\LearnLock.exe\"", Text("//t:Exec/t:Command"));
		Assert.Equal("--lock", Text("//t:Exec/t:Arguments"));
	}

	[Fact]
	public void NoRelaunchMeansNoRepetition()
	{
		var doc = new XmlDocument();
		doc.LoadXml(SetupPlanner.TaskXml(Emma, @"C:\x.exe", 0));
		Assert.DoesNotContain("Repetition", doc.OuterXml);
	}

	[Fact]
	public void MergeKeepsHandEditedSettingsAndOnlyReplacesThePinWhenANewOneIsTyped()
	{
		PinHash oldPin = PinHasher.Create("1111", iterations: 1000);
		var previous = new AppConfig { PassPercent = 80, Captions = false, OnFail = FailModes.Retry, ParentPin = oldPin };

		AppConfig kept = SetupPlanner.MergeConfig(previous, new SetupChoices { Language = "da", Frequency = Frequencies.OncePerDay });
		Assert.Equal(80, kept.PassPercent);
		Assert.False(kept.Captions);
		Assert.Equal(FailModes.Retry, kept.OnFail);
		Assert.Equal("da", kept.Language);
		Assert.Equal(Frequencies.OncePerDay, kept.Frequency);
		Assert.Same(oldPin, kept.ParentPin);

		AppConfig changed = SetupPlanner.MergeConfig(previous, new SetupChoices { NewPin = "2468" });
		Assert.True(PinHasher.Verify("2468", changed.ParentPin));
		Assert.False(PinHasher.Verify("1111", changed.ParentPin));

		AppConfig fresh = SetupPlanner.MergeConfig(null, new SetupChoices { NewPin = "2468" });
		Assert.Equal(70, fresh.PassPercent);
		Assert.Empty(Validation.CheckConfig(fresh));
	}

	[Fact]
	public void ValidationNeedsAChildAndAPin()
	{
		Assert.Equal(2, SetupPlanner.Validate(new SetupChoices(), pinAlreadySet: false).Count);
		Assert.Empty(SetupPlanner.Validate(new SetupChoices { Children = { Emma } }, pinAlreadySet: true));
		Assert.Single(SetupPlanner.Validate(new SetupChoices { Children = { Emma }, NewPin = "12" }, pinAlreadySet: true));
		Assert.Empty(SetupPlanner.Validate(new SetupChoices { Children = { Emma }, NewPin = "2468" }, pinAlreadySet: false));
	}

	[Fact]
	public void ARerunRemembersTaskManagerAndFindsUntickedChildren()
	{
		var previous = new InstallRecord
		{
			Users =
			{
				new InstalledChild { Account = Emma.Account, Sid = Emma.Sid, TaskManagerDisabled = true },
				new InstalledChild { Account = Oliver.Account, Sid = Oliver.Sid },
			},
		};

		var choices = new SetupChoices { Children = { Emma } };
		Assert.Equal(new[] { Oliver.Sid }, SetupPlanner.Removed(previous, choices.Children).Select(u => u.Sid));
		Assert.Empty(SetupPlanner.Removed(null, choices.Children));

		InstallRecord record = SetupPlanner.Record(choices, @"C:\Program Files\LearnLock", "1.1.0", c => c.Sid == Emma.Sid);
		Assert.Single(record.Users);
		Assert.True(record.Users[0].TaskManagerDisabled);
	}

	[Theory]
	// wasOff, wantOff, applying works, expected off afterwards, expected call (null = none)
	[InlineData(false, false, true, false, null)]
	[InlineData(false, true, true, true, true)]
	[InlineData(false, true, false, false, true)]   // could not turn it off (never signed in): not recorded as off
	[InlineData(true, true, false, true, true)]     // already off from before: stays recorded, so uninstall undoes it
	[InlineData(true, false, true, false, false)]   // unticked on a re-run: turned back on
	[InlineData(true, false, false, true, false)]   // turning it back on failed: still recorded as off
	public void TaskManagerStateFollowsTheCheckbox(bool wasOff, bool wantOff, bool works, bool expectedOff, bool? expectedCall)
	{
		bool? called = null;
		bool off = SetupPlanner.TaskManagerOff(wasOff, wantOff, disable => { called = disable; return works; });
		Assert.Equal(expectedOff, off);
		Assert.Equal(expectedCall, called);
	}

	[Fact]
	public void AnUpdateBringsNewVideosUnlessTheParentEditedThem()
	{
		string hash = SetupPlanner.ContentHash("{ \"topics\": [] }\n");
		Assert.True(SetupPlanner.ReplaceContent(null, null, reset: false), "first install");
		Assert.True(SetupPlanner.ReplaceContent("{ \"topics\": [] }\n", hash, reset: false), "untouched since the last install");
		Assert.True(SetupPlanner.ReplaceContent("{ \"topics\": [] }\r\n", hash, reset: false), "only the line endings differ");
		Assert.False(SetupPlanner.ReplaceContent("{ \"topics\": [1] }\n", hash, reset: false), "edited by the parent");
		Assert.False(SetupPlanner.ReplaceContent("{ \"topics\": [] }\n", null, reset: false), "unknown origin counts as edited");
		Assert.True(SetupPlanner.ReplaceContent("{ \"topics\": [1] }\n", hash, reset: true), "the parent asked for it");
	}

	[Fact]
	public void RecordSurvivesARoundTrip()
	{
		string path = Path.Combine(Path.GetTempPath(), $"learnlock-{Guid.NewGuid():N}.json");
		try
		{
			var record = new InstallRecord { InstallDir = "D", Version = "1", Users = { new InstalledChild { Account = "A", Sid = "S", TaskManagerDisabled = true } } };
			File.WriteAllText(path, SetupPlanner.Serialize(record));
			InstallRecord back = SetupPlanner.ReadRecord(path)!;
			Assert.Equal("S", back.Users.Single().Sid);
			Assert.True(back.Users.Single().TaskManagerDisabled);
			File.WriteAllText(path, "{ broken");
			Assert.Null(SetupPlanner.ReadRecord(path));
		}
		finally
		{
			File.Delete(path);
		}
	}
}
