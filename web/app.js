// LearnLock page. It only shows things: every decision (questions, grade, PIN, unlock) is made by the
// host (LockController in C#), which talks to this page through window.chrome.webview messages.
'use strict';

const STRINGS = {
  en: {
    loading: 'Getting ready…',
    topicsTitle: 'Hi! What do you want to learn about today?',
    topicsLead: 'Pick a topic and watch a short video. Then answer {n} questions. Get {k} right and the computer is yours!',
    step1: 'Watch the whole video',
    step2: 'Answer {n} questions',
    step3: '{k} right = unlocked',
    seen: '{a} of {b} videos watched',
    changeTopic: 'Choose another topic',
    watched: 'Watched {a} of {b}',
    videoHint: 'You can pause and go back, but not skip ahead.',
    videoHintSlow: 'You can pause and go back, but not skip ahead. Too fast? Slow it down with the gear button.',
    noSkipping: 'No skipping ahead!',
    noFaster: 'Normal speed or slower, please.',
    readyTitle: 'You watched the whole video!',
    readyText: 'Now {n} questions about it. You need {k} right answers.',
    startQuiz: 'Start the quiz',
    questionOf: 'Question {i} of {n}',
    back: 'Back',
    next: 'Next',
    finishQuiz: 'Hand in',
    passTitle: 'Well done!',
    passText: 'You got {c} of {n} right. The computer is yours!',
    passAll: 'Every single answer was right. Amazing!',
    passReview: 'Here is what you missed:',
    yourAnswer: 'Your answer: {a}',
    rightAnswer: 'Right answer: {a}',
    goToComputer: 'Start using the computer',
    failTitle: 'Almost!',
    failText: 'You got {c} of {n} right. You need {k}.',
    failRewatch: 'Watch the video again and look out for these:',
    failRetry: 'Think about these again:',
    watchAgain: 'Watch the video again',
    tryNewQuiz: 'Try a new quiz',
    noVideoTitle: 'The video will not load',
    noVideoQuiz: 'Check that the computer is on the internet and try again. You can also take the quiz without the video.',
    noVideoPin: 'Check that the computer is on the internet and try again, or ask a parent for help.',
    tryAgain: 'Try again',
    quizWithoutVideo: 'Quiz without the video',
    fatalTitle: 'Something is wrong with the lessons',
    fatalText: 'Please ask a parent to help.',
    byeTitle: 'Have fun!',
    pinTitle: 'Parent unlock',
    pinText: 'Enter the parent PIN.',
    pinWrong: 'Wrong PIN.',
    pinWait: 'Too many tries. Wait {s} seconds.',
    pinNone: 'No parent PIN has been set up.',
    cancel: 'Cancel',
    ok: 'OK',
  },
  da: {
    loading: 'Gør klar…',
    topicsTitle: 'Hej! Hvad vil du lære om i dag?',
    topicsLead: 'Vælg et emne, og se en kort video. Svar så på {n} spørgsmål. Får du {k} rigtige, er computeren din!',
    step1: 'Se hele videoen',
    step2: 'Svar på {n} spørgsmål',
    step3: '{k} rigtige = låst op',
    seen: '{a} af {b} videoer set',
    changeTopic: 'Vælg et andet emne',
    watched: 'Set {a} af {b}',
    videoHint: 'Du kan sætte på pause og spole tilbage, men ikke springe frem.',
    videoHintSlow: 'Du kan sætte på pause og spole tilbage, men ikke springe frem. For hurtigt? Gør den langsommere med tandhjulet.',
    noSkipping: 'Du kan ikke springe frem!',
    noFaster: 'Normal hastighed eller langsommere, tak.',
    readyTitle: 'Du har set hele videoen!',
    readyText: 'Nu kommer {n} spørgsmål om den. Du skal have {k} rigtige.',
    startQuiz: 'Start quizzen',
    questionOf: 'Spørgsmål {i} af {n}',
    back: 'Tilbage',
    next: 'Næste',
    finishQuiz: 'Aflever',
    passTitle: 'Godt klaret!',
    passText: 'Du fik {c} af {n} rigtige. Computeren er din!',
    passAll: 'Alle svar var rigtige. Fantastisk!',
    passReview: 'Det her missede du:',
    yourAnswer: 'Dit svar: {a}',
    rightAnswer: 'Rigtigt svar: {a}',
    goToComputer: 'Brug computeren',
    failTitle: 'Næsten!',
    failText: 'Du fik {c} af {n} rigtige. Du skal have {k}.',
    failRewatch: 'Se videoen igen, og hold øje med de her:',
    failRetry: 'Tænk lidt mere over de her:',
    watchAgain: 'Se videoen igen',
    tryNewQuiz: 'Prøv en ny quiz',
    noVideoTitle: 'Videoen vil ikke starte',
    noVideoQuiz: 'Tjek at computeren er på internettet, og prøv igen. Du kan også tage quizzen uden videoen.',
    noVideoPin: 'Tjek at computeren er på internettet, og prøv igen, eller bed en voksen om hjælp.',
    tryAgain: 'Prøv igen',
    quizWithoutVideo: 'Quiz uden video',
    fatalTitle: 'Der er noget galt med lektionerne',
    fatalText: 'Bed en voksen om hjælp.',
    byeTitle: 'God fornøjelse!',
    pinTitle: 'Lås op (forælder)',
    pinText: 'Skriv forælder-PIN.',
    pinWrong: 'Forkert PIN.',
    pinWait: 'For mange forsøg. Vent {s} sekunder.',
    pinNone: 'Der er ikke sat en forælder-PIN op.',
    cancel: 'Annuller',
    ok: 'OK',
  },
};

let T = STRINGS.en;
// LearnLock.exe --selftest (run by the CI on real Windows) opens index.html?selftest=1.
const SELFTEST = new URLSearchParams(window.location.search).has('selftest');
const state = {
  config: null,
  topics: [],
  topic: null,
  lesson: null,
  quiz: null,
  answers: [],
  order: [],
  index: 0,
  result: null,
  afterVideo: false,
  lessonPlayer: null,
  pin: '',
  pinTimer: null,
};

const $ = (id) => document.getElementById(id);
const fmt = (text, values) => text.replace(/\{(\w+)\}/g, (_, key) => (key in values ? values[key] : `{${key}}`));
const clock = (seconds) => {
  const s = Math.max(0, Math.floor(seconds));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
};

// ---------- talking to the host ----------

const host = {
  send(message) {
    const webview = window.chrome && window.chrome.webview;
    if (webview) webview.postMessage(message);
  },
  listen(handler) {
    const webview = window.chrome && window.chrome.webview;
    if (webview) webview.addEventListener('message', (event) => handler(event.data));
  },
};

window.addEventListener('error', (event) => host.send({ type: 'log', message: `${event.message} at ${event.lineno}` }));
window.addEventListener('unhandledrejection', (event) => host.send({ type: 'log', message: `promise: ${event.reason}` }));

// ---------- screens ----------

function show(name) {
  for (const section of document.querySelectorAll('.screen')) {
    section.classList.toggle('active', section.dataset.screen === name);
  }
  document.body.dataset.screen = name;
  $('app').scrollTop = 0;
}

function applyStrings() {
  const n = state.config ? state.config.questionsPerQuiz : 10;
  const k = state.config ? requiredFor(n) : 7;
  for (const el of document.querySelectorAll('[data-t]')) {
    el.textContent = fmt(T[el.dataset.t] || el.dataset.t, { n, k });
  }
  document.documentElement.lang = state.config ? state.config.language : 'en';
}

function requiredFor(total) {
  return Math.ceil((total * state.config.passPercent) / 100 - 1e-9);
}

// ---------- messages from the host ----------

host.listen((message) => {
  switch (message.type) {
    case 'init': return onInit(message);
    case 'lesson': return onLesson(message);
    case 'noVideo': return onNoVideo(message);
    case 'quiz': return onQuiz(message);
    case 'result': return onResult(message);
    case 'pinResult': return onPinResult(message);
    case 'openPin': return openPin(); // the host caught Ctrl+Alt+G (also while YouTube has the focus)
    case 'selftestVideos': return runSelfTest(message.videos);
    case 'selftestShotDone': return selfTestShotDone && selfTestShotDone();
    case 'selftestFrameTextDone': return selfTestFrameTexts && selfTestFrameTexts(message.texts);
    case 'error': return host.send({ type: 'log', message: `host said: ${message.message}` });
    default: return undefined;
  }
});

function onInit(message) {
  state.config = message;
  state.topics = message.topics;
  T = STRINGS[message.language] || STRINGS.en;
  applyStrings();
  if (message.fatal) {
    $('fatal-detail').textContent = message.fatal;
    show('fatal');
    return;
  }
  renderTopics();
  show('topics');
  if (SELFTEST) {
    setTimeout(() => host.send({ type: 'selftestReady', topics: document.querySelectorAll('.topic').length, layoutOk: cardsAreWhole() }), 800);
  }
}

function renderTopics() {
  const n = state.config.questionsPerQuiz;
  $('topics-lead').textContent = fmt(T.topicsLead, { n, k: requiredFor(n) });
  const grid = $('topic-grid');
  grid.textContent = '';
  for (const topic of state.topics) {
    const card = document.createElement('button');
    card.className = 'topic';
    card.type = 'button';
    card.style.setProperty('--topic', topic.color);
    card.innerHTML = '<span class="topic-art"></span><span class="topic-text"><span class="topic-title"></span><span class="topic-blurb"></span>'
      + '<span class="topic-foot"><span><span class="pips"></span><span class="topic-seen"></span></span><span class="go" data-art="arrow"></span></span></span>';
    card.querySelector('.topic-art').innerHTML = art(topic.icon);
    card.querySelector('.topic-title').textContent = topic.title;
    card.querySelector('.topic-blurb').textContent = topic.blurb;
    card.querySelector('.topic-seen').textContent = fmt(T.seen, { a: topic.videosSeen, b: topic.videos });
    for (let i = 0; i < topic.videos; i++) {
      const pip = document.createElement('span');
      pip.className = `pip${i < topic.videosSeen ? ' seen' : ''}`;
      card.querySelector('.pips').appendChild(pip);
    }
    paintArt(card);
    card.addEventListener('click', () => chooseTopic(topic));
    grid.appendChild(card);
  }
}

function chooseTopic(topic) {
  state.topic = topic;
  show('loading');
  host.send({ type: 'chooseTopic', topicId: topic.id });
}

function backToTopics() {
  stopPlayer();
  renderTopics();
  show('topics');
}

// ---------- video ----------

function onLesson(message) {
  state.lesson = message.video;
  state.topic = state.topics.find((t) => t.id === message.topicId) || state.topic;
  playLesson();
}

function playLesson() {
  stopPlayer();
  const video = state.lesson;
  $('video-topic').textContent = state.topic.title;
  $('video-title').textContent = video.title;
  $('video-channel').textContent = video.channel;
  $('video-hint').textContent = state.config.allowSlowerPlayback ? T.videoHintSlow : T.videoHint;
  updateProgress(0, video.seconds);
  show('video');

  const callbacks = {
    progress: updateProgress,
    toast,
    finished: () => {
      stopPlayer();
      state.afterVideo = true;
      host.send({ type: 'videoWatched', videoId: video.id });
    },
    failed: (code) => {
      stopPlayer();
      show('loading');
      host.send({ type: 'videoFailed', videoId: video.id, code: String(code) });
    },
  };
  const options = { captions: state.config.captions, allowSlower: state.config.allowSlowerPlayback, language: state.config.language };
  state.lessonPlayer = window.LEARNLOCK_FAKE_PLAYER
    ? new FakeLesson($('player'), video, callbacks, window.LEARNLOCK_FAKE_PLAYER)
    : new YouTubeLesson($('player'), video, callbacks, options);
}

function stopPlayer() {
  if (state.lessonPlayer) {
    state.lessonPlayer.destroy();
    state.lessonPlayer = null;
  }
}

function updateProgress(watched, duration) {
  const total = duration > 0 ? duration : state.lesson.seconds;
  $('watch-bar').style.width = `${Math.min(100, (watched / total) * 100)}%`;
  $('watch-text').textContent = fmt(T.watched, { a: clock(watched), b: clock(total) });
}

let toastTimer = null;
function toast(text) {
  const el = $('toast');
  el.textContent = text;
  el.classList.add('show');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => el.classList.remove('show'), 2200);
}

let youTubeApi = null;
function loadYouTubeApi() {
  if (window.YT && window.YT.Player) return Promise.resolve(window.YT);
  if (youTubeApi) return youTubeApi;
  youTubeApi = new Promise((resolve, reject) => {
    const fail = (why) => { youTubeApi = null; reject(new Error(why)); };
    if (navigator.onLine === false) { fail('offline'); return; }
    const timer = setTimeout(() => fail('timeout'), 15000);
    window.onYouTubeIframeAPIReady = () => { clearTimeout(timer); resolve(window.YT); };
    const script = document.createElement('script');
    script.src = 'https://www.youtube.com/iframe_api';
    script.async = true;
    script.onerror = () => { clearTimeout(timer); script.remove(); fail('offline'); };
    document.head.appendChild(script);
  });
  return youTubeApi;
}

// Plays one YouTube video and only reports "finished" when it has really been watched to the end:
// jumping ahead is undone, and faster-than-normal speed is turned back down.
class YouTubeLesson {
  constructor(container, video, callbacks, options) {
    this.video = video;
    this.callbacks = callbacks;
    this.maxWatched = 0;
    this.duration = video.seconds;
    this.done = false;
    this.destroyed = false;
    this.timer = null;
    this.mount = document.createElement('div');
    container.textContent = '';
    container.appendChild(this.mount);

    loadYouTubeApi().then((YT) => {
      if (this.destroyed) return;
      this.YT = YT;
      this.player = new YT.Player(this.mount, {
        host: 'https://www.youtube-nocookie.com', // privacy-enhanced mode: no tracking cookies before play
        videoId: video.youtubeId,
        width: '100%',
        height: '100%',
        playerVars: {
          autoplay: 1,
          controls: 1,
          disablekb: 1,
          fs: 0,
          rel: 0,
          playsinline: 1,
          iv_load_policy: 3,
          cc_load_policy: options.captions ? 1 : 0,
          cc_lang_pref: 'en',
          hl: options.language,
          origin: window.location.origin,
        },
        events: {
          onReady: () => this.onReady(),
          onStateChange: (event) => this.onStateChange(event.data),
          onPlaybackRateChange: (event) => this.onRate(event.data, options.allowSlower),
          onError: (event) => this.fail(event.data),
        },
      });
    }).catch((error) => this.fail(error.message));
  }

  onReady() {
    if (this.destroyed) return;
    const d = this.player.getDuration();
    if (d > 0) this.duration = d;
    this.player.playVideo();
    this.timer = setInterval(() => this.tick(), 500);
  }

  tick() {
    if (!this.player || this.done || typeof this.player.getCurrentTime !== 'function') return;
    const d = this.player.getDuration();
    if (d > 0) this.duration = d;
    const t = this.player.getCurrentTime();
    if (t > this.maxWatched + 2.5) {
      this.player.seekTo(this.maxWatched, true);
      this.callbacks.toast(T.noSkipping);
    } else if (t > this.maxWatched) {
      this.maxWatched = t;
    }
    this.callbacks.progress(this.maxWatched, this.duration);
  }

  onStateChange(playerState) {
    if (this.done || playerState !== this.YT.PlayerState.ENDED) return;
    if (this.maxWatched >= this.duration - 4) {
      this.done = true;
      this.callbacks.progress(this.duration, this.duration);
      this.callbacks.finished();
    } else {
      this.player.seekTo(this.maxWatched, true);
      this.player.playVideo();
      this.callbacks.toast(T.noSkipping);
    }
  }

  onRate(rate, allowSlower) {
    if (rate > 1 || (!allowSlower && rate < 1)) {
      this.player.setPlaybackRate(1);
      this.callbacks.toast(T.noFaster);
    }
  }

  fail(code) {
    if (this.destroyed || this.done) return;
    this.done = true;
    if (typeof code === 'number' && this.player) {
      // YouTube's own message ("Video unavailable", why) goes to learnlock.log for the parent.
      host.send({ type: 'logPlayerText', code });
      setTimeout(() => this.callbacks.failed(code), 1200);
      return;
    }
    this.callbacks.failed(code);
  }

  destroy() {
    this.destroyed = true;
    clearInterval(this.timer);
    if (this.player && typeof this.player.destroy === 'function') {
      try { this.player.destroy(); } catch (e) { /* the iframe is already gone */ }
    }
    this.mount.remove();
  }
}

// Stands in for YouTube in the automated UI test (tests/ui), which has no internet.
class FakeLesson {
  constructor(container, video, callbacks, options) {
    this.destroyed = false;
    const seconds = options.seconds || 2;
    container.innerHTML = '<div class="fake-player"><span class="icon" data-art="play"></span></div>';
    paintArt(container);
    if ((options.failIds || []).includes(video.youtubeId)) {
      setTimeout(() => !this.destroyed && callbacks.failed(150), 50);
      return;
    }
    let watched = 0;
    this.timer = setInterval(() => {
      watched = Math.min(seconds, watched + 0.25);
      callbacks.progress(watched * (video.seconds / seconds), video.seconds);
      if (watched >= seconds) {
        clearInterval(this.timer);
        if (!this.destroyed) callbacks.finished();
      }
    }, 250);
  }

  destroy() {
    this.destroyed = true;
    clearInterval(this.timer);
  }
}

// ---------- self-test (CI on real Windows) ----------

// Plays every video, muted, in this very page and reports whether YouTube really started it: proves the
// IDs exist, allow embedding and play with our origin in WebView2. A screenshot is taken of each one.
async function runSelfTest(videos) {
  const results = [];
  for (const video of videos) {
    const result = await selfTestVideo(video, 'https://www.youtube-nocookie.com');
    const botCheck = (result.playerText || []).some((text) => /not a bot/i.test(text));
    if (!result.ok && !botCheck) {
      // Does the privacy-enhanced host matter? Try the normal one too (no use when YouTube refuses the machine).
      const again = await selfTestVideo(video, 'https://www.youtube.com');
      result.withYoutubeCom = { ok: again.ok, error: again.error, playerText: again.playerText };
    }
    results.push(result);
  }
  host.send({ type: 'selftestDone', results });
}

let selfTestFrameTexts = null;
function selfTestReadPlayer() {
  return new Promise((resolve) => {
    const done = (texts) => { selfTestFrameTexts = null; resolve(texts || []); };
    selfTestFrameTexts = done;
    host.send({ type: 'selftestFrameText' });
    setTimeout(() => done(['(no answer)']), 6000);
  });
}

// The cards' picture and text must reach both edges of the card: an older WebView2 once left a gap.
function cardsAreWhole() {
  const width = (el) => el.getBoundingClientRect().width;
  return [...document.querySelectorAll('.topic')].every((card) => ['.topic-art', '.topic-text'].every((part) => Math.abs(width(card) - width(card.querySelector(part))) < 1.5));
}

let selfTestShotDone = null;
function selfTestShot(name) {
  return new Promise((resolve) => {
    const done = () => { selfTestShotDone = null; resolve(); };
    selfTestShotDone = done;
    host.send({ type: 'selftestShot', name });
    setTimeout(done, 8000);
  });
}

function selfTestVideo(video, playerHost) {
  return new Promise((resolve) => {
    $('video-topic').textContent = 'Self-test';
    $('video-title').textContent = video.title;
    $('video-channel').textContent = video.channel;
    $('watch-text').textContent = video.youtubeId;
    show('video');
    const mount = document.createElement('div');
    $('player').textContent = '';
    $('player').appendChild(mount);
    let player = null;
    let settled = false;
    let playing = false;
    const finish = (result) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      try { if (player) player.destroy(); } catch (e) { /* already gone */ }
      resolve({ id: video.id, youtubeId: video.youtubeId, control: !!video.control, expectedSeconds: video.seconds, ...result });
    };
    const timer = setTimeout(() => finish({ ok: false, error: 'timeout (no playback within 40 s)' }), 40000);
    loadYouTubeApi().then((YT) => {
      player = new YT.Player(mount, {
        host: playerHost,
        videoId: video.youtubeId,
        width: '100%',
        height: '100%',
        playerVars: { autoplay: 1, mute: 1, controls: 1, rel: 0, playsinline: 1, cc_load_policy: 1, cc_lang_pref: 'en', origin: window.location.origin },
        events: {
          onReady: () => player.playVideo(),
          onStateChange: (event) => {
            if (event.data !== YT.PlayerState.PLAYING || playing) return;
            playing = true;
            setTimeout(async () => {
              const seconds = Math.round(player.getDuration());
              const title = player.getVideoData ? player.getVideoData().title : '';
              await selfTestShot(video.id);
              finish({ ok: true, seconds, title });
            }, 3000);
          },
          onError: async (event) => {
            if (settled) return;
            await new Promise((r) => setTimeout(r, 1500)); // let the player draw its message
            const playerText = await selfTestReadPlayer();
            await selfTestShot(`${video.id}-error`);
            finish({ ok: false, error: `YouTube error ${event.data}`, playerText });
          },
        },
      });
    }).catch((error) => finish({ ok: false, error: `YouTube API: ${error.message}` }));
  });
}

function onNoVideo(message) {
  $('novideo-text').textContent = message.canTakeQuiz ? T.noVideoQuiz : T.noVideoPin;
  $('novideo-quiz').hidden = !message.canTakeQuiz;
  show('novideo');
}

// ---------- quiz ----------

function onQuiz(message) {
  state.quiz = message;
  state.answers = message.questions.map(() => null);
  state.order = message.questions.map((q) => shuffle(q.options.map((_, i) => i)));
  state.index = 0;
  if (state.afterVideo) {
    state.afterVideo = false;
    $('ready-text').textContent = fmt(T.readyText, { n: message.questions.length, k: message.required });
    show('ready');
  } else {
    renderQuestion();
    show('quiz');
  }
}

function shuffle(list) {
  for (let i = list.length - 1; i > 0; i--) {
    const j = Math.floor(Math.random() * (i + 1));
    [list[i], list[j]] = [list[j], list[i]];
  }
  return list;
}

function renderQuestion() {
  const { questions } = state.quiz;
  const i = state.index;
  const question = questions[i];
  $('quiz-count').textContent = fmt(T.questionOf, { i: i + 1, n: questions.length });
  const dots = $('quiz-dots');
  dots.textContent = '';
  questions.forEach((_, k) => {
    const dot = document.createElement('span');
    dot.className = `dot${k === i ? ' current' : state.answers[k] !== null ? ' done' : ''}`;
    dots.appendChild(dot);
  });
  $('quiz-question').textContent = question.text;
  const box = $('quiz-options');
  box.textContent = '';
  state.order[i].forEach((original, shown) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = `option${state.answers[i] === original ? ' selected' : ''}`;
    button.setAttribute('role', 'radio');
    button.setAttribute('aria-checked', String(state.answers[i] === original));
    button.innerHTML = '<span class="option-letter"></span><span class="option-text"></span>';
    button.querySelector('.option-letter').textContent = 'ABCDEF'[shown];
    button.querySelector('.option-text').textContent = question.options[original];
    button.addEventListener('click', () => pick(original));
    box.appendChild(button);
  });
  $('quiz-back').style.visibility = i === 0 ? 'hidden' : 'visible';
  const last = i === questions.length - 1;
  $('quiz-next').textContent = last ? T.finishQuiz : T.next;
  $('quiz-next').disabled = state.answers[i] === null;
}

function pick(original) {
  state.answers[state.index] = original;
  renderQuestion();
}

function nextQuestion() {
  if (state.answers[state.index] === null) return;
  if (state.index < state.quiz.questions.length - 1) {
    state.index++;
    renderQuestion();
    return;
  }
  $('quiz-next').disabled = true;
  host.send({
    type: 'submit',
    answers: state.quiz.questions.map((q, i) => ({ questionId: q.id, option: state.answers[i] })),
  });
}

function previousQuestion() {
  if (state.index > 0) {
    state.index--;
    renderQuestion();
  }
}

// ---------- result ----------

function onResult(message) {
  state.result = message;
  const byId = new Map(state.quiz.questions.map((q) => [q.id, q]));
  const values = { c: message.correct, n: message.total, k: message.required };
  const review = $('result-review');
  review.textContent = '';
  $('result-score').innerHTML = scoreRing(message.correct, message.total, message.required);

  if (message.passed) {
    $('result-title').textContent = T.passTitle;
    const missed = message.review.filter((r) => !r.isCorrect);
    $('result-text').textContent = `${fmt(T.passText, values)} ${missed.length ? T.passReview : T.passAll}`;
    for (const item of missed) {
      const q = byId.get(item.questionId);
      review.appendChild(reviewItem(q.text, [
        { kind: 'wrong', icon: 'cross', text: fmt(T.yourAnswer, { a: q.options[item.chosen] }) },
        { kind: 'right', icon: 'check', text: fmt(T.rightAnswer, { a: q.options[item.correctOption] }) },
      ]));
    }
    $('result-go').textContent = T.goToComputer;
    $('result-go').onclick = finish;
  } else {
    const rewatch = message.next === 'rewatch';
    $('result-title').textContent = T.failTitle;
    $('result-text').textContent = `${fmt(T.failText, values)} ${rewatch ? T.failRewatch : T.failRetry}`;
    for (const id of message.wrongQuestionIds) {
      review.appendChild(reviewItem(byId.get(id).text, []));
    }
    $('result-go').textContent = rewatch ? T.watchAgain : T.tryNewQuiz;
    $('result-go').onclick = rewatch ? playLesson : () => host.send({ type: 'retryQuiz' });
  }
  show('result');
}

function reviewItem(question, lines) {
  const item = document.createElement('div');
  item.className = 'review-item';
  const q = document.createElement('div');
  q.className = 'review-q';
  q.textContent = question;
  item.appendChild(q);
  for (const line of lines) {
    const a = document.createElement('div');
    a.className = `review-a ${line.kind}`;
    a.innerHTML = `<span class="icon">${art(line.icon)}</span>`;
    a.append(line.text);
    item.appendChild(a);
  }
  return item;
}

function finish() {
  show('bye');
  host.send({ type: 'finish' });
}

// ---------- parent PIN ----------

function openPin() {
  if (!$('pin-overlay').hidden || document.body.dataset.screen === 'bye') return;
  state.pin = '';
  $('pin-msg').textContent = '';
  renderPin();
  $('pin-overlay').hidden = false;
}

function closePin() {
  $('pin-overlay').hidden = true;
  state.pin = '';
}

function renderPin() {
  const dots = $('pin-dots');
  dots.textContent = '';
  for (let i = 0; i < Math.max(4, state.pin.length); i++) {
    const dot = document.createElement('span');
    dot.className = `pin-dot${i < state.pin.length ? ' filled' : ''}`;
    dots.appendChild(dot);
  }
}

function buildKeypad() {
  const pad = $('keypad');
  for (const key of ['1', '2', '3', '4', '5', '6', '7', '8', '9', '⌫', '0', 'ok']) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = `key${key === 'ok' ? ' ok' : ''}`;
    button.dataset.key = key;
    if (key === '⌫') button.innerHTML = `<span class="icon">${art('erase')}</span>`;
    else button.textContent = key === 'ok' ? T.ok : key;
    button.addEventListener('click', () => pressKey(key));
    pad.appendChild(button);
  }
}

function pressKey(key) {
  if ($('keypad').classList.contains('waiting')) return;
  if (key === 'ok') {
    if (state.pin.length >= 4) host.send({ type: 'pin', pin: state.pin });
    return;
  }
  if (key === '⌫') state.pin = state.pin.slice(0, -1);
  else if (state.pin.length < 8) state.pin += key;
  $('pin-msg').textContent = '';
  renderPin();
}

function onPinResult(message) {
  if (message.ok) {
    closePin();
    stopPlayer();
    show('bye');
    return;
  }
  state.pin = '';
  renderPin();
  const card = document.querySelector('.pin-card');
  card.classList.remove('shake');
  void card.offsetWidth;
  card.classList.add('shake');
  if (message.notConfigured) {
    $('pin-msg').textContent = T.pinNone;
  } else if (message.wait > 0) {
    waitForPin(message.wait);
  } else {
    $('pin-msg').textContent = T.pinWrong;
  }
}

function waitForPin(seconds) {
  const pad = $('keypad');
  let left = seconds;
  pad.classList.add('waiting');
  for (const key of pad.children) key.disabled = true;
  const tick = () => {
    $('pin-msg').textContent = fmt(T.pinWait, { s: left });
    if (left-- <= 0) {
      clearInterval(state.pinTimer);
      pad.classList.remove('waiting');
      for (const key of pad.children) key.disabled = false;
      $('pin-msg').textContent = '';
    }
  };
  clearInterval(state.pinTimer);
  tick();
  state.pinTimer = setInterval(tick, 1000);
}

// ---------- wiring ----------

function wire() {
  $('video-change').addEventListener('click', backToTopics);
  $('ready-go').addEventListener('click', () => { renderQuestion(); show('quiz'); });
  $('quiz-next').addEventListener('click', nextQuestion);
  $('quiz-back').addEventListener('click', previousQuestion);
  $('novideo-retry').addEventListener('click', () => state.topic && chooseTopic(state.topic));
  $('novideo-topics').addEventListener('click', backToTopics);
  $('novideo-quiz').addEventListener('click', () => { show('loading'); host.send({ type: 'startQuizOffline' }); });
  $('pin-cancel').addEventListener('click', closePin);
  buildKeypad();

  document.addEventListener('keydown', (event) => {
    // The hidden parent shortcut. The host catches it too (needed while the video has the focus);
    // this covers the page having the focus. event.code is the physical key, whatever the layout.
    if (event.ctrlKey && event.altKey && event.code === 'KeyG') {
      event.preventDefault();
      openPin();
      return;
    }
    if (!$('pin-overlay').hidden) {
      if (/^[0-9]$/.test(event.key)) pressKey(event.key);
      else if (event.key === 'Backspace') pressKey('⌫');
      else if (event.key === 'Enter') pressKey('ok');
      else if (event.key === 'Escape') closePin();
      event.preventDefault();
      return;
    }
    if (document.body.dataset.screen === 'quiz') {
      const n = '1234'.indexOf(event.key) >= 0 ? Number(event.key) - 1 : 'abcd'.indexOf(event.key.toLowerCase());
      const order = state.order[state.index];
      if (n >= 0 && order && n < order.length) pick(order[n]);
      else if (event.key === 'Enter') nextQuestion();
    }
  });

  // Text selection, dragging and the right-click menu have no use here and only confuse.
  document.addEventListener('contextmenu', (event) => event.preventDefault());
  document.addEventListener('dragstart', (event) => event.preventDefault());
}

paintArt();
wire();
applyStrings();
show('loading');
host.send({ type: 'hello' });
