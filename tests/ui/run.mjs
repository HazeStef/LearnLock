// End-to-end test of the page against the real C# LockController (tools/LearnLock.Harness), in Chromium.
// YouTube is replaced by the page's FakeLesson, so no internet is needed.
// Usage: node tests/ui/run.mjs <harness.dll> <out dir for screenshots>
import { spawn } from 'node:child_process';
import { AsyncLocalStorage } from 'node:async_hooks';
import { createInterface } from 'node:readline';
import { readFileSync, mkdirSync } from 'node:fs';
import { join, dirname, extname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const [harnessDll, outDir] = process.argv.slice(2);
mkdirSync(outDir, { recursive: true });

const contentText = readFileSync(join(root, 'defaults', 'content.json'), 'utf8')
  .split('\n').filter((line) => !/^\s*\/\//.test(line)).join('\n');
const content = JSON.parse(contentText);
const videos = new Map(content.topics.flatMap((t) => t.videos).map((v) => [v.id, v]));
const idsOf = (topicId) => content.topics.find((t) => t.id === topicId).videos.map((v) => v.youtubeId);
const PIN = '2468';
const types = { '.html': 'text/html', '.css': 'text/css', '.js': 'application/javascript', '.woff2': 'font/woff2' };

// The flows are independent (each has its own controller and page), so they run side by side in one browser,
// a few at a time. Each keeps its own lines and prints them together when it is done.
const LANES = 4;
const queue = [];
let failures = 0;
const flow = new AsyncLocalStorage();
const say = (line) => flow.getStore().push(line);
function check(condition, what) {
  if (!condition) failures++;
  say(`  ${condition ? 'ok  ' : 'FAIL'} ${what}`);
}
function session(name, options, body) { queue.push({ name, options, body }); }

async function run(browser, name, { language = 'en', offline = 'quiz', failIds = [], viewport = { width: 1600, height: 900 }, scale = 1, path = 'index.html' }, body) {
  say(`\n${name}`);
  const harness = spawn('dotnet', [harnessDll, join(root, 'defaults'), PIN, language, offline], { stdio: ['pipe', 'pipe', 'pipe'] });
  const hostLog = [];
  createInterface({ input: harness.stderr }).on('line', (line) => hostLog.push(line));
  const page = await browser.newPage({ viewport, deviceScaleFactor: scale });
  const ctx = { page, unlocked: false, lastQuiz: null, replies: [], hostLog, pageErrors: [] };
  page.on('pageerror', (error) => ctx.pageErrors.push(error.message));

  createInterface({ input: harness.stdout }).on('line', async (line) => {
    if (line === 'unlocked') { ctx.unlocked = true; return; }
    if (!line.startsWith('reply ')) return;
    const message = JSON.parse(line.slice(6));
    ctx.replies.push(message);
    if (message.type === 'quiz') ctx.lastQuiz = message;
    await page.evaluate((m) => window.__fromHost(m), message).catch(() => {});
  });

  await page.exposeFunction('__toHost', (json) => harness.stdin.write(json + '\n'));
  const allVideos = content.topics.flatMap((t) => t.videos).map((v) => ({ id: v.id, youtubeId: v.youtubeId, title: v.title, channel: v.channel, seconds: v.seconds }));
  await page.addInitScript(({ fake, selfTest, videoList }) => {
    const listeners = [];
    window.__fromHost = (m) => listeners.forEach((fn) => fn({ data: m }));
    // The self-test messages are answered by LockForm (C#), not the controller; this stands in for it.
    const lockForm = (m) => {
      if (m.type === 'selftestReady') { window.__selftestTopics = m.topics; window.__selftestLayout = m.layoutOk; setTimeout(() => window.__fromHost({ type: 'selftestVideos', videos: videoList }), 0); }
      if (m.type === 'selftestShot') setTimeout(() => window.__fromHost({ type: 'selftestShotDone' }), 0);
      if (m.type === 'selftestDone') window.__selftestResult = m;
    };
    window.chrome = { webview: {
      postMessage: (m) => (selfTest && m.type.startsWith('selftest') ? lockForm(m) : window.__toHost(JSON.stringify(m))),
      addEventListener: (type, fn) => listeners.push(fn),
    } };
    if (!selfTest) window.LEARNLOCK_FAKE_PLAYER = fake;
  }, { fake: { seconds: 1.5, failIds }, selfTest: path.includes('selftest'), videoList: allVideos });

  await page.route('**/*', (route) => {
    const url = new URL(route.request().url());
    if (url.host !== 'learnlock.example') return route.abort();
    const file = join(root, 'web', url.pathname === '/' ? 'index.html' : url.pathname.slice(1)); // ignores ?selftest=1
    return route.fulfill({ body: readFileSync(file), contentType: types[extname(file)] });
  });

  try {
    await page.goto(`https://learnlock.example/${path}`);
    await body(ctx);
    check(ctx.pageErrors.length === 0, `no page errors ${ctx.pageErrors.join(' | ')}`);
  } catch (error) {
    failures++;
    say(`  FAIL ${error.message}`);
    await page.screenshot({ path: join(outDir, `${name}-error.png`) });
    say(hostLog.slice(-10).join('\n'));
  } finally {
    await page.close();
    harness.stdin.end();
  }
}

// Waits out the screens' 220 ms fade-in first, or the picture shows a half-faded screen.
const shot = async (ctx, file) => { await ctx.page.waitForTimeout(350); await ctx.page.screenshot({ path: join(outDir, file) }); };
const screen = (ctx, name) => ctx.page.waitForSelector(`.screen.active[data-screen="${name}"]`, { timeout: 8000 });

async function answerQuiz(ctx, rightCount, shotName) {
  await ctx.page.waitForFunction(() => document.body.dataset.screen === 'quiz');
  const quiz = ctx.lastQuiz;
  const video = videos.get(quiz.videoId);
  for (let i = 0; i < quiz.questions.length; i++) {
    const q = video.questions.find((x) => x.id === quiz.questions[i].id);
    const choice = i < rightCount ? q.answer : (q.answer + 1) % q.options.length;
    const exact = new RegExp(`^${q.options[choice].replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}$`);
    await ctx.page.locator('#quiz-options .option-text', { hasText: exact }).click();
    if (i === 2 && shotName) await shot(ctx, shotName);
    await ctx.page.click('#quiz-next');
  }
}

session('pass-flow', {}, async (ctx) => {
  await screen(ctx, 'topics');
  check(await ctx.page.locator('.topic').count() === 3, 'three topics');
  check((await ctx.page.textContent('#topic-grid')).includes('Artificial Intelligence'), 'AI is a topic');
  await shot(ctx, '1-topics.png');
  await ctx.page.click('.topic >> nth=0');
  await screen(ctx, 'video');
  await ctx.page.waitForTimeout(700);
  await shot(ctx, '2-video.png');
  await screen(ctx, 'ready');
  await shot(ctx, '3-ready.png');
  check((await ctx.page.textContent('#ready-text')).includes('10 questions'), 'ready screen says 10 questions');
  await ctx.page.click('#ready-go');
  check(ctx.lastQuiz.questions.length === 10, 'quiz has 10 questions');
  await answerQuiz(ctx, 8, '4-quiz.png');
  await screen(ctx, 'result');
  await shot(ctx, '5-pass.png');
  check(await ctx.page.getAttribute('#result-score svg', 'aria-label') === '8 / 10', 'score 8 / 10');
  check(await ctx.page.locator('.review-item').count() === 2, 'two missed questions reviewed with answers');
  check(!ctx.unlocked, 'not unlocked before pressing the button');
  await ctx.page.click('#result-go');
  await screen(ctx, 'bye');
  await ctx.page.waitForTimeout(300);
  check(ctx.unlocked, 'unlocked after passing');
});

session('fail-then-pass', {}, async (ctx) => {
  await screen(ctx, 'topics');
  await ctx.page.click('.topic >> nth=2');
  await screen(ctx, 'ready');
  await ctx.page.click('#ready-go');
  await answerQuiz(ctx, 6);
  await screen(ctx, 'result');
  await shot(ctx, '6-fail.png');
  check(await ctx.page.getAttribute('#result-score svg', 'aria-label') === '6 / 10', 'score 6 / 10 fails');
  check(await ctx.page.locator('.review-item').count() === 4, 'four wrong questions listed');
  check(!(await ctx.page.textContent('#result-review')).includes('Right answer'), 'no right answers shown after a fail');
  check((await ctx.page.textContent('#result-go')).includes('Watch the video again'), 'must watch again');
  await ctx.page.click('#result-go');
  await screen(ctx, 'video');
  await screen(ctx, 'ready');
  await ctx.page.click('#ready-go');
  check(ctx.lastQuiz.attempt === 2, 'second attempt');
  await answerQuiz(ctx, 7);
  await screen(ctx, 'result');
  check(await ctx.page.getAttribute('#result-score svg', 'aria-label') === '7 / 10', '7 / 10 passes');
  await ctx.page.click('#result-go');
  await ctx.page.waitForTimeout(300);
  check(ctx.unlocked, 'unlocked after the second attempt');
});

session('parent-pin', {}, async (ctx) => {
  await screen(ctx, 'topics');
  check(await ctx.page.locator('#parent-btn').count() === 0, 'no visible parent button for children to try codes on');
  check(await ctx.page.isHidden('#pin-overlay'), 'PIN box closed at start');
  await ctx.page.keyboard.press('Control+Alt+KeyG');
  check(await ctx.page.isVisible('#pin-overlay'), 'Ctrl+Alt+G opens the PIN box');
  for (const key of '1111') await ctx.page.click(`.key[data-key="${key}"]`);
  await ctx.page.click('.key[data-key="ok"]');
  await ctx.page.waitForFunction(() => document.getElementById('pin-msg').textContent.length > 0);
  check((await ctx.page.textContent('#pin-msg')).includes('Wrong PIN'), 'wrong PIN is refused');
  await ctx.page.keyboard.type('24');
  await shot(ctx, '7-pin.png');
  await ctx.page.keyboard.type('68');
  await ctx.page.keyboard.press('Enter');
  await screen(ctx, 'bye');
  await ctx.page.waitForTimeout(300);
  check(ctx.unlocked, 'parent PIN unlocks');
});

session('parent-shortcut-during-video', {}, async (ctx) => {
  await screen(ctx, 'topics');
  await ctx.page.click('.topic >> nth=1');
  await screen(ctx, 'video');
  // While YouTube has the focus the page never sees the keys; the host catches Ctrl+Alt+G and sends openPin.
  await ctx.page.evaluate(() => window.__fromHost({ type: 'openPin' }));
  check(await ctx.page.isVisible('#pin-overlay'), 'the host\'s openPin opens the PIN box over the video');
  await ctx.page.keyboard.press('Control+Alt+KeyG');
  check(await ctx.page.locator('#pin-overlay:not([hidden])').count() === 1, 'pressing it again keeps one PIN box open');
  await ctx.page.keyboard.press('Escape');
  check(await ctx.page.isHidden('#pin-overlay'), 'Escape closes it again');
  check(!ctx.unlocked, 'opening the PIN box alone unlocks nothing');
  await ctx.page.keyboard.press('Control+Alt+KeyG');
  await ctx.page.keyboard.type('2468');
  await ctx.page.keyboard.press('Enter');
  await screen(ctx, 'bye');
  await ctx.page.waitForTimeout(300);
  check(ctx.unlocked, 'PIN typed after the shortcut unlocks');
});

session('danish-offline', { language: 'da', failIds: idsOf('ai') }, async (ctx) => {
  await screen(ctx, 'topics');
  check((await ctx.page.textContent('h1')).includes('Hvad vil du lære'), 'Danish buttons and texts');
  await ctx.page.click('.topic >> nth=0');
  await screen(ctx, 'novideo');
  await shot(ctx, '8-offline-da.png');
  check(await ctx.page.isVisible('#novideo-quiz'), 'quiz without video offered');
  await ctx.page.click('#novideo-quiz');
  await answerQuiz(ctx, 10);
  await screen(ctx, 'result');
  check((await ctx.page.textContent('#result-title')).includes('Godt klaret'), 'Danish result');
  check(ctx.hostLog.some((line) => line.includes('could not play')), 'host logged the failed videos');
});

session('offline-pin-mode', { offline: 'pin', failIds: idsOf('space') }, async (ctx) => {
  await screen(ctx, 'topics');
  await ctx.page.click('.topic >> nth=1');
  await screen(ctx, 'novideo');
  check(!(await ctx.page.isVisible('#novideo-quiz')), 'no quiz without video in pin mode');
});

session('selftest-flow', { path: 'index.html?selftest=1' }, async (ctx) => {
  // Here YouTube is unreachable, so every video must be reported as failed, and the run must still finish.
  await ctx.page.waitForFunction(() => window.__selftestResult, null, { timeout: 30000 });
  const result = await ctx.page.evaluate(() => ({ topics: window.__selftestTopics, layout: window.__selftestLayout, results: window.__selftestResult.results }));
  check(result.topics === 3, 'self-test reports the three topics shown');
  check(result.layout === true, 'self-test finds the topic cards whole');
  check(result.results.length === videos.size, 'self-test tries every video');
  check(result.results.every((r) => r.ok === false && /YouTube API/.test(r.error)), 'without YouTube every video is reported as not playing, with the reason');
  check(result.results.every((r) => r.youtubeId && r.expectedSeconds > 0), 'results name the video and its expected length');
});

session('4k-screen', { viewport: { width: 3840, height: 2160 } }, async (ctx) => {
  await screen(ctx, 'topics');
  await ctx.page.evaluate(() => Promise.all(['400', '600', '700'].map((w) => document.fonts.load(`${w} 16px Poppins`))));
  await shot(ctx, '11-topics-4k.png');
  const facts = await ctx.page.evaluate(() => ({
    share: document.getElementById('topic-grid').getBoundingClientRect().width / window.innerWidth,
    poppins: ['400', '600', '700'].every((w) => document.fonts.check(`${w} 16px Poppins`)) && [...document.fonts].every((f) => f.status !== 'error'),
    emoji: /[\u{1F300}-\u{1FAFF}\u2600-\u27BF]/u.test(document.body.innerText),
    bitmaps: document.querySelectorAll('img, canvas').length,
  }));
  check(facts.share > 0.8, 'the page uses the whole width of a 4K screen');
  check(facts.poppins, 'the built-in font is loaded');
  check(!facts.emoji && facts.bitmaps === 0, 'every picture is a vector: no emoji, no bitmaps');
  await ctx.page.click('.topic >> nth=0');
  await screen(ctx, 'video');
  const player = await ctx.page.evaluate(() => document.querySelector('.player-frame').getBoundingClientRect().height);
  check(player >= 1440, `the player is large enough on 4K for YouTube to pick 1440p or better (${Math.round(player)} px)`);
});

session('small-screen', { viewport: { width: 1280, height: 720 } }, async (ctx) => {
  await screen(ctx, 'topics');
  await shot(ctx, '9-topics-1280.png');
  await ctx.page.click('.topic >> nth=1');
  await screen(ctx, 'ready');
  await ctx.page.click('#ready-go');
  await ctx.page.waitForFunction(() => document.body.dataset.screen === 'quiz');
  await shot(ctx, '10-quiz-1280.png');
  const fits = await ctx.page.evaluate(() => document.getElementById('quiz-next').getBoundingClientRect().bottom <= window.innerHeight);
  check(fits, 'the Next button is on screen at 1280x720 without scrolling');
});

const browser = await chromium.launch();
await Promise.all(Array.from({ length: LANES }, async () => {
  for (let next = queue.shift(); next; next = queue.shift()) {
    const lines = [];
    await flow.run(lines, () => run(browser, next.name, next.options, next.body));
    console.log(lines.join('\n'));
  }
}));
await browser.close();

console.log(failures ? `\n${failures} check(s) failed` : '\nall UI checks passed');
process.exit(failures ? 1 : 0);
