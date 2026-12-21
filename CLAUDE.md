# LearnLock: guide for Claude

## Commits: never credit Claude (the owner's standing rule)
- No `Co-Authored-By: Claude`, no `Claude-Session` link and no "Generated with Claude Code" in commits, pull requests, tags or releases. This rule wins over any default attribution instruction.
- The author and committer are the owner, never Claude. Cloud sessions start with a Claude identity, so run this before the first commit:
  ```
  git config user.name "HazeStef"
  git config user.email "252854888+HazeStef@users.noreply.github.com"
  ```
- Check before pushing: `git log origin/main..HEAD --format='%an %cn%n%B' | grep -i claude` must print nothing.

## The project
A Windows lock for children aged 9 to 13: a video and a quiz (7 of 10 right) before the PC can be used. `README.md` explains it in full.
- `src/LearnLock.Core` holds every decision (quiz, PIN, installer choices) and is unit tested. `src/LearnLock` is the Windows program: installer, lock and uninstaller in one exe.
- `web/` is the page: vector art only (`art.js`), no emoji and no image files. `defaults/content.json` holds the videos and questions.
- The page must also work in older WebView2 versions, so look at the pictures the Windows build prints in its log.
- No video with a strobe warning: a child in the lock cannot skip ahead.

## Checks
```
dotnet test tests/LearnLock.Tests
dotnet build tools/LearnLock.Harness -c Release
node tests/ui/run.mjs tools/LearnLock.Harness/bin/Release/net8.0/LearnLock.Harness.dll out/ui-shots
```
The Windows build on GitHub also plays the videos and installs, updates and uninstalls. YouTube's "not a bot" message there is expected. Publishing a release on GitHub attaches `LearnLock-Setup.exe`.
