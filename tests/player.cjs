// Minimal DOM with deterministic media events and timers. No network or playback.
function runPlayerTests(html) {
  const timers = new Map(), messages = [], videos = [], elements = new Map();
  let serial = 0;
  function schedule(fn, ms) { timers.set(++serial, { fn, ms }); return serial; }
  function tick(ms) {
    const timer = [...timers.entries()].find(([, v]) => v.ms === ms);
    if (!timer) throw new Error('No timer for ' + ms);
    timers.delete(timer[0]);
    timer[1].fn();
  }
  function check(condition, name) { if (!condition) throw new Error(name); }
  class Element {
    listeners = new Map();
    style = {};
    dataset = {};
    classList = { add() {}, remove() {}, toggle() {} };
    currentTime = 0;
    paused = true;
    readyState = 0;
    addEventListener(type, fn) {
      if (!this.listeners.has(type)) this.listeners.set(type, new Set());
      this.listeners.get(type).add(fn);
    }
    removeEventListener(type, fn) { this.listeners.get(type)?.delete(fn); }
    emit(type) { for (const fn of [...this.listeners.get(type) || []]) fn({}); }
    appendChild(el) { videos.push(el); }
    play() { this.paused = false; this.emit('playing'); return Promise.resolve(); }
    pause() { this.paused = true; this.emit('pause'); }
    load() {}
    canPlayType() { return ''; }
    removeAttribute() {}
    remove() { this.removed = true; }
  }
  const doc = new Element(), win = new Element();
  win.chrome = { webview: { postMessage: m => messages.push(m) } };
  doc.createElement = () => new Element();
  doc.getElementById = id => {
    check(html.includes('id="' + id + '"'), 'missing ' + id);
    if (!elements.has(id)) elements.set(id, new Element());
    return elements.get(id);
  };
  const script = html.split('<script>')[1].split('</script>')[0]
    .replace('__VIDEO_URL_JSON__', '["https://example.org/a.mp4","https://example.org/b.webm"]')
    .replace('/*__VIDEO_META_JSON__*/null', '{"session":3}');
  const run = new Function('document','window','setTimeout','clearTimeout','performance','URL',script);
  run(doc, win, schedule, n => timers.delete(n), {now: () => 1}, class {});
  const first = videos[0];
  first.emit('loadedmetadata');
  check(first.paused, 'metadata is not a frame');
  first.readyState = 2;
  first.emit('loadeddata');
  check(!first.paused && messages.includes('ready:3') && messages.includes('playing:3'), 'first frame');
  first.emit('waiting');
  win.launcherPause();
  check(first.paused, 'hidden video must pause');
  win.launcherResume();
  check(!first.paused, 'resume playback');
  check(![...timers.values()].some(t => t.ms === 12000), 'stall guard stopped when hidden');
  first.currentTime = 24;
  first.emit('waiting');
  tick(12000);
  const second = videos[1];
  check(first.removed && second.src.endsWith('.webm'), 'stalled source replaced');
  second.readyState = 3;
  second.emit('canplay');
  check(second.currentTime === 24, 'position preserved');
  second.emit('error');
  check(messages.includes('failed:3'), 'all sources failed');
  elements.get('retryBtn').emit('click');
  check(messages.includes('retry:3'), 'retry must refresh metadata');
}

runPlayerTests(require('node:fs').readFileSync('AchievementLauncher/ReleaseVideoPlayer.html', 'utf8'));
console.log('Player controls, retry, failover and playback position OK');

function checkYouTube(page) {
  const events = [], players = [], ticks = new Map();
  let seq = 0;
  function tick(ms) {
    const next = [...ticks].find(([, v])=>v.ms === ms);
    if (!next) throw Error('YouTube missing timer ' + ms);
    ticks.delete(next[0]); next[1].fn();
  }
  const doc = { body: { replaceChildren() {} }, createElement(){ return {}; } };
  const win = {chrome:{webview:{postMessage:s=>events.push(s)}}};
  const api = win.YT = {Player:class {
    constructor(el, o) { players.push(this); this.o = o; }
    mute(){ this.muted = true; }
    playVideo(){ this.plays = (this.plays || 0) + 1; this.playing = !this.block; }
    getPlayerState(){ return this.playing ? 1 : 2; }
    pauseVideo(){ this.playing = false; }
    destroy(){ this.removed = true; }
  }};
  const script = page.split('<script>')[1].split('</script>')[0];
  const run = new Function('window','document','location','URLSearchParams','YT','setTimeout','clearTimeout',script);
  run(win,doc,{search:'?v=12345678901&v=12345678902',origin:'https://test.invalid'},URLSearchParams,api,(fn,ms)=>{ ticks.set(++seq,{fn,ms}); return seq; },i=>ticks.delete(i));
  win.onYouTubeIframeAPIReady();
  const first = players[0];
  win.launcherPause();
  first.o.events.onReady({target:first});
  if (first.plays) throw Error('Started in hidden tab');
  first.block = true;
  win.launcherResume();
  tick(1800);
  if (!first.muted || first.plays !== 2) throw Error('No retry for stuck poster');
  first.o.events.onAutoplayBlocked();
  if (!events.includes('manual:0') || ticks.size) throw Error('Blocked autoplay loop');
  players[0].o.events.onError();
  const next = players[1];
  if (!players[0].removed || next.o.videoId !== '12345678902') throw Error('YouTube embed failover');
  next.o.events.onReady({target:next});
  if (!next.playing || !events.includes('ready:1')) throw Error('YouTube readiness');
  first.o.events.onAutoplayBlocked();
  if (next.muted) throw Error('Stale player changed current clip');
  next.o.events.onAutoplayBlocked();
  if (!next.muted || next.plays !== 2) throw Error('Missing silent retry');
  next.o.events.onStateChange({target:next,data:1});
  if (!events.includes('playing:1') || ticks.size) throw Error('First frame not detected');
  win.launcherPause();
  if (next.playing) throw Error('YouTube playback when hidden');
  win.launcherResume();
  if (!next.playing) throw Error('YouTube resume');
  next.o.events.onStateChange({target:next,data:1});
  next.pauseVideo();
  win.launcherPause(); win.launcherResume();
  if (next.playing || ticks.size) throw Error('Resumed a manual pause');
  next.o.events.onError();
  if (!events.includes('failed')) throw Error('Missing recovery UI');
}
checkYouTube(require('node:fs').readFileSync('AchievementLauncher/Player/YouTube.html', 'utf8'));
console.log('YouTube iframe playback, pause and recovery OK');
