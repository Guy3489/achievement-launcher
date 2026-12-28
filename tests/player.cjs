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
