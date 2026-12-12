// The browser side of RecursiveAI.OneApp.Browser: applies OneUI change sets to the real DOM, sends DOM events back to .NET, and
// registers each component as a custom element. Plain ES module, no dependencies. The protocol it implements is documented in
// docs/browser.md; the packed commit layout is written by OneApp.Browser.Internal.ChangeEncoder.
//
// A page uses it with one module script:
//   import { boot } from './oneui-browser.js';
//   await boot();

const FORMAT = 1;           // layout of a packed commit
const MIN_PROTOCOL = 1, MAX_PROTOCOL = 6; // OneUI change-set protocol versions this bridge applies (2 adds CreateElementNS and Focus, 3 the scroll changes, 4 typed property values, 5 window and document listeners, 6 dialog, popover and fullscreen commands)
const ROOT = 1;             // id of the container node each element owns
const WINDOW = -1, DOCUMENT = -2; // the reserved ids of the page's window and document (protocol 5); they travel as 4294967295 and 4294967294

// Change kinds, in the order of OneUI.Components.ChangeKind.
const CreateElement = 0, CreateText = 1, Insert = 2, Move = 3, Remove = 4, SetAttribute = 5, RemoveAttribute = 6, SetText = 7,
  AddClass = 8, RemoveClass = 9, SetStyle = 10, RemoveStyle = 11, SetProperty = 12, AddListener = 13, RemoveListener = 14,
  AddStyleSheet = 15, CreateElementNS = 16, Focus = 17, ScrollIntoView = 18, ScrollTo = 19, ScrollBy = 20,
  ShowModal = 21, ShowDialog = 22, CloseDialog = 23, ShowPopover = 24, HidePopover = 25, TogglePopover = 26, RequestFullscreen = 27, ExitFullscreen = 28;
const BEHAVIORS = ['auto', 'instant', 'smooth']; // ScrollBehavior, by number

const decoder = new TextDecoder();
const hosts = new Map();    // host id -> Host, for every connected custom element
let nextHost = 1;
let onCommit = null;        // optional boot() callback that receives the cost of each applied commit
let applying = 0;           // > 0 while a commit is being applied: events the DOM raises meanwhile wait in `deferred`
const deferred = [];        // [host, node id, target id, type, modifiers, detail] (the DispatchRich arguments) raised during apply, delivered once it has finished
let dotnet = null;          // the .NET exports, once boot() has loaded the runtime
const sheetCache = new Map(); // CSS text -> CSSStyleSheet, shared by every element that adopts it

/** The DOM state of one custom element: the nodes .NET knows by id and the listeners it asked for. */
class Host {
  constructor(id, element, root, shadow) {
    this.id = id;
    this.element = element;
    this.root = root;
    this.shadow = shadow;
    this.nodes = new Map([[ROOT, root]]);
    this.ids = new WeakMap();
    this.listeners = new Map(); // node id -> Map(type -> function)
    this.sheets = new Set();    // keys already added
    this.sequence = 0;
  }

  node(id) {
    if (id === WINDOW) return window;
    if (id === DOCUMENT) return document;
    const n = this.nodes.get(id);
    if (n === undefined) throw new Error(`oneui: change names unknown node ${id}`);
    return n;
  }

  /** Forgets a removed subtree so ids never leak; the node's own listeners are collected with it. */
  release(node) {
    const id = this.ids.get(node);
    if (id !== undefined) {
      this.nodes.delete(id);
      this.listeners.delete(id);
    }
    for (let c = node.firstChild; c !== null; c = c.nextSibling) this.release(c);
  }

  /** The id of the nearest ancestor-or-self that .NET created, for an event's target. */
  idOf(node) {
    for (let n = node; n; n = n.parentNode) {
      const id = this.ids.get(n);
      if (id !== undefined) return id;
    }
    return 0;
  }
}

/** Reads the varints and strings of one packed commit. */
class Reader {
  constructor(bytes) { this.b = bytes; this.p = 0; }
  byte() {
    const v = this.b[this.p++];
    if (v === undefined) throw new Error('oneui: truncated commit');
    return v;
  }
  double() {
    if (this.p + 8 > this.b.length) throw new Error('oneui: truncated commit');
    const v = new DataView(this.b.buffer, this.b.byteOffset + this.p, 8).getFloat64(0, true);
    this.p += 8;
    return v;
  }
  int() {
    let r = 0, scale = 1, byte;
    do {
      byte = this.b[this.p++];
      if (byte === undefined) throw new Error('oneui: truncated commit');
      r += (byte & 0x7f) * scale;
      scale *= 128;
    } while (byte & 0x80);
    return r;
  }
}

function adoptable(css) {
  let s = sheetCache.get(css);
  if (s === undefined) {
    s = new CSSStyleSheet();
    s.replaceSync(css);
    sheetCache.set(css, s);
  }
  return s;
}

function addStyleSheet(host, key, css) {
  if (host.sheets.has(key)) return;
  host.sheets.add(key);
  if (host.shadow && 'adoptedStyleSheets' in host.root) {
    host.root.adoptedStyleSheets = [...host.root.adoptedStyleSheets, adoptable(css)];
  } else {
    const style = document.createElement('style');
    style.dataset.oneuiKey = key;
    style.textContent = css;
    host.root.appendChild(style);
  }
}

/** A DataTransfer as the component model reads it: the formats with their text (readable in the events where the browser allows it) and the files' descriptions. */
function transferOf(dt) {
  if (!dt) return null;
  const data = {};
  for (const format of dt.types) {
    if (format === 'Files') continue;
    try { data[format] = dt.getData(format); } catch { /* protected mode */ }
  }
  const files = [];
  for (const f of dt.files ?? []) files.push({ name: f.name, type: f.type, size: f.size });
  // Before the drop a browser lists the files as the "Files" type only; the page can still tell that files are coming.
  const hasFiles = Array.prototype.includes.call(dt.types, 'Files');
  return { data, files, hasFiles, effectAllowed: dt.effectAllowed, dropEffect: dt.dropEffect };
}

/** The content of dropped files, by handle, from the drop until the handlers of that event have run. A File can only be read asynchronously. */
const droppedFiles = new Map();
let nextFileHandle = 1;
const MAX_DROPPED_BYTES = 64 * 1024 * 1024;
const dropReads = new WeakMap();

/** Reads the files of a drop once per event, however many components listen: resolves with a handle per file (0 when it was too big or unreadable). */
function readDrop(e) {
  let read = dropReads.get(e);
  if (read === undefined) {
    const files = Array.from(e.dataTransfer.files);
    read = Promise.all(files.map(async (f) => {
      if (f.size > MAX_DROPPED_BYTES) return 0;
      try {
        const handle = nextFileHandle++;
        droppedFiles.set(handle, new Uint8Array(await f.arrayBuffer()));
        return handle;
      } catch { return 0; }
    }));
    dropReads.set(e, read);
    // The handlers read what they want while they run, and the .NET side keeps its own copy; the bridge's copy goes with the event.
    read.then((handles) => setTimeout(() => { for (const h of handles) droppedFiles.delete(h); }, 0));
  }
  return read;
}

/** The bytes of a dropped file for the .NET side; an empty array when the handle is gone. */
function takeFile(handle) {
  return droppedFiles.get(handle) ?? new Uint8Array(0);
}

/** The fields of a real event that its .NET payload class reads, as one object. */
function detailOf(host, e, t, type) {
  const d = {};
  const id = (n) => (n ? host.idOf(n) : 0);
  if ('clientX' in e) {
    d.button = e.button | 0; d.buttons = e.buttons | 0; d.detail = e.detail | 0;
    d.clientX = e.clientX; d.clientY = e.clientY; d.pageX = e.pageX; d.pageY = e.pageY;
    d.screenX = e.screenX; d.screenY = e.screenY; d.offsetX = e.offsetX; d.offsetY = e.offsetY;
    d.relatedTarget = id(e.relatedTarget);
  }
  if (typeof PointerEvent !== 'undefined' && e instanceof PointerEvent) {
    d.pointerId = e.pointerId; d.pointerType = e.pointerType; d.isPrimary = e.isPrimary;
    d.width = e.width; d.height = e.height; d.pressure = e.pressure; d.tangentialPressure = e.tangentialPressure;
    d.tiltX = e.tiltX; d.tiltY = e.tiltY; d.twist = e.twist;
    d.altitudeAngle = e.altitudeAngle; d.azimuthAngle = e.azimuthAngle;
  }
  if (type === 'wheel') { d.deltaX = e.deltaX; d.deltaY = e.deltaY; d.deltaZ = e.deltaZ; d.deltaMode = e.deltaMode; }
  if (type === 'keydown' || type === 'keyup' || type === 'keypress') {
    d.key = e.key || ''; d.code = e.code || ''; d.repeat = e.repeat; d.isComposing = e.isComposing; d.location = e.location;
  }
  if (type === 'input' || type === 'change' || type === 'beforeinput') {
    const isForm = type !== 'beforeinput';
    d.value = isForm && t && typeof t.value === 'string' ? t.value : '';
    d.checked = !!(isForm && t && t.checked);
    d.inputType = e.inputType || ''; d.data = e.data ?? null; d.isComposing = !!e.isComposing;
    if (e.dataTransfer) d.dataTransfer = transferOf(e.dataTransfer);
  }
  if (type.startsWith('composition')) d.data = e.data || '';
  if (type === 'copy' || type === 'cut' || type === 'paste') d.clipboardData = transferOf(e.clipboardData);
  if (type.startsWith('drag') || type === 'drop') d.dataTransfer = transferOf(e.dataTransfer);
  if (type.startsWith('touch')) {
    const list = (l) => Array.from(l ?? [], (p) => ({
      identifier: p.identifier, target: id(p.target), clientX: p.clientX, clientY: p.clientY, pageX: p.pageX, pageY: p.pageY,
      screenX: p.screenX, screenY: p.screenY, radiusX: p.radiusX, radiusY: p.radiusY, rotationAngle: p.rotationAngle, force: p.force,
    }));
    d.touches = list(e.touches); d.targetTouches = list(e.targetTouches); d.changedTouches = list(e.changedTouches);
  }
  if (type === 'focus' || type === 'blur' || type === 'focusin' || type === 'focusout') d.relatedTarget = id(e.relatedTarget);
  if (type === 'resize') { d.innerWidth = window.innerWidth; d.innerHeight = window.innerHeight; }
  if (type === 'visibilitychange') d.hidden = document.hidden;
  return d;
}

/** Applies what the handlers decided (the data of a copy, a drag's effects) to the real event. */
function applyAnswer(e, type, answer) {
  if (answer.f & 1) e.stopPropagation();
  if (answer.f & 2) e.preventDefault();
  if (answer.d === undefined) return;
  const dt = type === 'copy' || type === 'cut' ? e.clipboardData : e.dataTransfer;
  if (!dt) return;
  if (type === 'dragstart' || type === 'copy' || type === 'cut') {
    // Only a handler that took the event over (copy) or set data (dragstart) replaces what the browser would use.
    if (type !== 'dragstart' && !(answer.f & 2)) return;
    for (const format of Object.keys(answer.d)) dt.setData(format, answer.d[format]);
  }
  if (type === 'dragstart') dt.effectAllowed = answer.allowed;
  if (type === 'dragenter' || type === 'dragover') dt.dropEffect = answer.drop;
}

/** Where a listener is attached: the document's selection changes are announced on the document, and every listening component hears them. */
function listenTarget(node, type) {
  return type === 'selectionchange' && node.nodeName !== 'INPUT' && node.nodeName !== 'TEXTAREA' ? document : node;
}

/** The id a commit names: the two reserved ids come over as unsigned numbers. */
function nodeId(wire) {
  return wire === 4294967295 ? WINDOW : wire === 4294967294 ? DOCUMENT : wire;
}

function listenerFor(host, id, type) {
  return (e) => {
    const t = e.target;
    const mods = (e.shiftKey ? 1 : 0) | (e.ctrlKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0);
    if (type === 'drop' && e.dataTransfer && e.dataTransfer.files.length > 0 && applying === 0) {
      // A File's content arrives asynchronously, so the handlers run once it has. The page listens for drop, so it takes the files itself: the
      // browser must not open them in place of the page (that decision cannot wait), and stopPropagation of such a drop arrives too late to count.
      e.preventDefault();
      const detailNow = detailOf(host, e, t, type);
      const targetId = host.idOf(t);
      readDrop(e).then((handles) => {
        detailNow.dataTransfer.files.forEach((f, i) => { f.handle = handles[i] ?? 0; });
        dotnet.DispatchRich(host.id, id, targetId, type, mods, JSON.stringify(detailNow));
      });
      return;
    }
    const detail = JSON.stringify(detailOf(host, e, t, type));
    const args = [host.id, id, host.idOf(t), type, mods, detail];
    if (applying > 0) {
      // element.focus() raises focus events synchronously, inside the commit; the component model is not re-entered from there.
      // Such an event is not cancelable, so there is nothing to answer.
      if (deferred.length === 0) queueMicrotask(flushDeferred);
      deferred.push(args);
      return;
    }
    applyAnswer(e, type, JSON.parse(dotnet.DispatchRich(...args)));
  };
}

function flushDeferred() {
  // Dispatching can commit again and raise more events; those append to the same queue and run in order.
  for (let i = 0; i < deferred.length; i++) dotnet.DispatchRich(...deferred[i]);
  deferred.length = 0;
}

/** The DOM node an element's component knows by id (for a script-element proxy), or null. */
export function nodeOf(hostId, nodeId) {
  return hosts.get(hostId)?.nodes.get(nodeId) ?? null;
}

/** The custom element of a host, or null once it was unmounted. */
function hostElement(hostId) {
  return hosts.get(hostId)?.element ?? null;
}

/**
 * Whether an element is the page's fullscreen element, or holds it. The Fullscreen API's answer, so it follows Escape and the browser's own exit.
 */
function isFullscreen(hostId) {
  const e = hosts.get(hostId)?.element;
  const f = document.fullscreenElement;
  return e != null && f != null && (f === e || e.contains(f) || f.contains(e));
}

/** Enters fullscreen with the element, or leaves it. Rejects the way the Fullscreen API does (no user gesture, not allowed by policy). */
async function setFullscreen(hostId, on) {
  const e = hosts.get(hostId)?.element;
  if (e == null) throw new Error('oneui: fullscreen for an unmounted element');
  if (on) {
    if (!document.fullscreenEnabled) throw new Error('fullscreen is not available in this document');
    await e.requestFullscreen();
  } else if (document.fullscreenElement != null) {
    await document.exitFullscreen();
  }
}

/** The node the host's component renders into: the shadow root, or the element without one. Null once unmounted. */
function hostRoot(hostId) {
  return hosts.get(hostId)?.root ?? null;
}

/** Whether an element still knows a node id: false once the node was removed. */
function hasNode(hostId, nodeId) {
  return hosts.get(hostId)?.nodes.has(nodeId) ?? false;
}

/**
 * Carries out a dialog, popover or fullscreen command (protocol 6) with the DOM method of the same name. The producer has already checked the
 * state the DOM would throw about, so a call the DOM still refuses (the page changed meanwhile) is reported and the commit goes on.
 */
function runCommand(kind, node, value) {
  try {
    switch (kind) {
      case ShowModal: node.showModal(); break;
      case ShowDialog: node.show(); break;
      case CloseDialog: if (value === null) node.close(); else node.close(value); break;
      case ShowPopover: node.showPopover(); break;
      case HidePopover: node.hidePopover(); break;
      case TogglePopover: if (value === null) node.togglePopover(); else node.togglePopover(value === 'true'); break;
      // The request answers with fullscreenchange or fullscreenerror on the element; the promise only repeats the failure.
      case RequestFullscreen: node.requestFullscreen()?.catch?.(() => {}); break;
      case ExitFullscreen: document.exitFullscreen()?.catch?.(() => {}); break;
    }
  } catch (e) {
    console.warn(`oneui: change kind ${kind} was refused: ${e?.message ?? e}`);
  }
}

/** Applies one packed commit (see ChangeEncoder) to a host's DOM. */
function apply(hostId, view) {
  const host = hosts.get(hostId);
  if (host === undefined) throw new Error(`oneui: commit for unknown element ${hostId}`);
  const started = onCommit === null ? 0 : performance.now();
  const r = new Reader(view.slice());
  if (r.int() !== FORMAT) throw new Error('oneui: unknown commit format; the bridge and the .NET package differ in version');
  const version = r.int();
  if (version < MIN_PROTOCOL || version > MAX_PROTOCOL) {
    throw new Error(`oneui: change-set protocol version ${version} is not supported (this bridge applies ${MIN_PROTOCOL} to ${MAX_PROTOCOL}); update oneui-browser.js with the .NET package`);
  }
  const sequence = r.int();
  if (sequence !== host.sequence + 1) throw new Error(`oneui: commit ${sequence} follows ${host.sequence}; a commit was lost`);
  host.sequence = sequence;
  const stringCount = r.int(), poolBytes = r.int(), opCount = r.int();
  const lengths = new Array(stringCount);
  for (let i = 0; i < stringCount; i++) lengths[i] = r.int();
  // One decode for the whole pool; lengths are UTF-16 code units, so slicing the decoded text is exact.
  const pool = decoder.decode(r.b.subarray(r.p, r.p + poolBytes));
  r.p += poolBytes;
  const strings = new Array(stringCount);
  for (let i = 0, at = 0; i < stringCount; at += lengths[i++]) strings[i] = pool.substr(at, lengths[i]);

  const { nodes, ids } = host;
  let focusIds = null, commands = null;
  applying++;
  try {
  for (let n = 0; n < opCount; n++) {
    const kind = r.b[r.p++];
    switch (kind) {
      case CreateElement: {
        const id = r.int();
        const el = document.createElement(strings[r.int()]);
        nodes.set(id, el); ids.set(el, id);
        break;
      }
      case CreateElementNS: {
        // The name keeps its case (viewBox-style attributes and linearGradient need it); the namespace comes after it in the pool.
        const id = r.int(), name = strings[r.int()];
        const el = document.createElementNS(strings[r.int()], name);
        nodes.set(id, el); ids.set(el, id);
        break;
      }
      case Focus:
        // Applied after the rest of the commit, so a node created and inserted in the same commit can take focus.
        (focusIds ??= []).push(r.int());
        break;
      case CreateText: {
        const id = r.int();
        const t = document.createTextNode(strings[r.int()]);
        nodes.set(id, t); ids.set(t, id);
        break;
      }
      case Insert:
      case Move: {
        const parent = host.node(r.int()), child = host.node(r.int()), beforeId = r.int();
        const before = beforeId === 0 ? null : host.node(beforeId);
        // moveBefore keeps focus, selection and running animations of a node that only changes place.
        if (kind === Move && typeof parent.moveBefore === 'function') {
          try { parent.moveBefore(child, before); break; } catch { /* a move the DOM refuses falls back to insertBefore */ }
        }
        parent.insertBefore(child, before);
        break;
      }
      case Remove: {
        const node = host.node(r.int());
        node.remove();
        host.release(node);
        break;
      }
      case SetAttribute: {
        const node = host.node(r.int()), name = strings[r.int()];
        node.setAttribute(name, strings[r.int()]);
        break;
      }
      case RemoveAttribute: {
        const node = host.node(r.int());
        node.removeAttribute(strings[r.int()]);
        break;
      }
      case SetText: {
        const node = host.node(r.int());
        node.data = strings[r.int()];
        break;
      }
      case AddClass: {
        const node = host.node(r.int());
        node.classList.add(strings[r.int()]);
        break;
      }
      case RemoveClass: {
        const node = host.node(r.int());
        node.classList.remove(strings[r.int()]);
        break;
      }
      case SetStyle: {
        const node = host.node(r.int()), name = strings[r.int()];
        node.style.setProperty(name, strings[r.int()]);
        break;
      }
      case RemoveStyle: {
        const node = host.node(r.int());
        node.style.removeProperty(strings[r.int()]);
        break;
      }
      case SetProperty: {
        const node = host.node(r.int()), name = strings[r.int()], text = strings[r.int()];
        // Protocol 4 types the value: 0 none (the text form), 1 null, 2 text, 3 boolean, 4 number.
        let value = text;
        if (version >= 4) {
          const k = r.byte();
          if (k === 1) value = null;
          else if (k === 3) value = r.byte() !== 0;
          else if (k === 4) value = r.double();
        }
        if (name === 'checked' && typeof value !== 'boolean') {
          node.checked = value === 'true';
        } else if (node[name] !== value) {
          // Assigning the value a control already has would move its caret.
          node[name] = value;
        }
        break;
      }
      case AddListener: {
        const id = nodeId(r.int()), type = strings[r.int()], node = host.node(id);
        let byType = host.listeners.get(id);
        if (byType === undefined) host.listeners.set(id, byType = new Map());
        if (!byType.has(type)) {
          const fn = listenerFor(host, id, type);
          byType.set(type, fn);
          listenTarget(node, type).addEventListener(type, fn);
        }
        break;
      }
      case RemoveListener: {
        const id = nodeId(r.int()), type = strings[r.int()], node = host.node(id);
        const fn = host.listeners.get(id)?.get(type);
        if (fn !== undefined) {
          listenTarget(node, type).removeEventListener(type, fn);
          host.listeners.get(id).delete(type);
        }
        break;
      }
      case ScrollIntoView: {
        const node = host.node(r.int()), block = strings[r.int()], inline = strings[r.int()], behavior = BEHAVIORS[r.int()] ?? 'auto';
        // A text node or a detached element has nothing to scroll to; the DOM call is skipped for it.
        if (node.nodeType === 1) node.scrollIntoView({ block, inline, behavior });
        break;
      }
      case ScrollTo:
      case ScrollBy: {
        const node = host.node(r.int()), a = r.int(), b = r.int(), behavior = BEHAVIORS[r.int()] ?? 'auto';
        // 0 is null (an axis left alone); a non-finite number counts as 0, as ScrollToOptions normalisation does.
        const num = (i) => { const v = Number(strings[i - 1]); return Number.isFinite(v) ? v : 0; };
        const o = { behavior };
        if (a !== 0) o.left = num(a);
        if (b !== 0) o.top = num(b);
        if (node.nodeType === 1) { if (kind === ScrollTo) node.scrollTo(o); else node.scrollBy(o); }
        break;
      }
      case AddStyleSheet: {
        const key = strings[r.int()];
        addStyleSheet(host, key, strings[r.int()]);
        break;
      }
      case ShowModal:
      case ShowDialog:
      case ShowPopover:
      case HidePopover:
      case RequestFullscreen:
        // The element may still be detached while the commit is applied, so the call waits for the end of it.
        (commands ??= []).push([kind, host.node(r.int()), null]);
        break;
      case CloseDialog:
      case TogglePopover: {
        const node = host.node(r.int()), v = r.int();
        (commands ??= []).push([kind, node, v === 0 ? null : strings[v - 1]]);
        break;
      }
      case ExitFullscreen:
        (commands ??= []).push([kind, null, null]);
        break;
      default:
        throw new Error(`oneui: unknown change kind ${kind}`);
    }
  }
  if (commands !== null) for (const [kind, node, value] of commands) runCommand(kind, node, value);
  // A node that was removed again, is detached or is not focusable is skipped: focus() does nothing for it.
  if (focusIds !== null) for (const id of focusIds) nodes.get(id)?.focus?.();
  } finally {
    applying--;
  }
  if (onCommit !== null) onCommit({ host: hostId, sequence, ops: opCount, bytes: r.b.length, ms: performance.now() - started });
}

// ---- Queries: .NET asks the real DOM about layout and focus (UiContext.GetBoundingClientRect and friends). Every function answers with
// plain numbers; an unknown node, or one with no layout box, gets an empty array / 0 / false. Pending commits were applied before the call.

function elementOf(hostId, id) {
  const n = hosts.get(hostId)?.nodes.get(id);
  return n !== undefined && n.nodeType === 1 ? n : null;
}

/** Whether an element takes part in layout: attached and not display:none (getClientRects is empty otherwise). */
function hasBox(el) {
  return el !== null && el.isConnected && el.getClientRects().length > 0;
}

function queryRect(hostId, id) {
  const el = elementOf(hostId, id);
  if (!hasBox(el)) return [];
  const r = el.getBoundingClientRect();
  return [r.x, r.y, r.width, r.height];
}

function queryViewport() {
  const e = document.documentElement;
  return [e.clientWidth, e.clientHeight];
}

function queryScroll(hostId, id) {
  const el = elementOf(hostId, id);
  if (!hasBox(el)) return [];
  return [el.scrollLeft, el.scrollTop, el.scrollWidth, el.scrollHeight, el.clientWidth, el.clientHeight];
}

/** True when the element or an ancestor, also across shadow roots, has the inert attribute. */
function isInert(el) {
  for (let n = el; n; n = n.parentNode ?? n.host ?? null) {
    if (n.nodeType === 1 && n.hasAttribute('inert')) return true;
  }
  return false;
}

/** Whether Tab can reach the element: HTML sequential focus navigation without tabindex < 0, disabled, hidden or inert elements. */
function tabbable(el) {
  if (el.tabIndex < 0) return false;
  if (el.matches(':disabled') || (el.localName === 'input' && el.type === 'hidden')) return false;
  if (isInert(el)) return false;
  return typeof el.checkVisibility === 'function' ? el.checkVisibility({ visibilityProperty: true }) : hasBox(el);
}

function queryTabbable(hostId, id) {
  const host = hosts.get(hostId);
  const root = elementOf(hostId, id);
  if (host === undefined || root === null) return [];
  const found = [];
  for (const el of root.querySelectorAll('*')) {
    const nid = host.ids.get(el);
    if (nid !== undefined && tabbable(el)) found.push([nid, el.tabIndex, found.length]);
  }
  // Positive tabindex values first in ascending order, then the rest in tree order.
  found.sort((a, b) => (a[1] > 0 ? a[1] : Infinity) - (b[1] > 0 ? b[1] : Infinity) || a[2] - b[2]);
  return found.map((f) => f[0]);
}

function queryActive(hostId) {
  const host = hosts.get(hostId);
  if (host === undefined) return 0;
  const active = host.shadow ? host.root.activeElement : (host.element.contains(document.activeElement) ? document.activeElement : null);
  return active ? host.idOf(active) : 0;
}

function queryContains(hostId, ancestor, id) {
  const host = hosts.get(hostId);
  const a = host?.nodes.get(ancestor), n = host?.nodes.get(id);
  return a !== undefined && n !== undefined && a.contains(n);
}

/** Dialog, popover and fullscreen state of an element, as text: connected, dialog, open, modal, popover kind, popover open, returnValue, fullscreen. */
function queryElementState(hostId, id) {
  const el = elementOf(hostId, id);
  if (el === null) return [];
  const flag = (b) => (b ? '1' : '0');
  const matches = (sel) => { try { return el.matches(sel); } catch { return false; } };
  const dialog = el.localName === 'dialog';
  const kind = el.hasAttribute('popover') ? (el.popover === 'manual' || el.popover === 'hint' ? el.popover : 'auto') : '';
  return [flag(el.isConnected), flag(dialog), flag(dialog && el.hasAttribute('open')), flag(dialog && matches(':modal')), kind,
    flag(kind !== '' && matches(':popover-open')), dialog ? el.returnValue : '', flag(document.fullscreenElement === el)];
}

function queryInert(hostId, id) {
  const el = elementOf(hostId, id);
  return el !== null && isInert(el);
}

// ---- Timers for UiContext.Scheduler: setTimeout calls back into .NET, which runs the component's callback as one batch.
const timers = new Map();
function startTimer(timer, ms) {
  timers.set(timer, setTimeout(() => { timers.delete(timer); dotnet.Fire(timer); }, ms));
}
function stopTimer(timer) {
  clearTimeout(timers.get(timer));
  timers.delete(timer);
}

// ---- Device services: position, camera, "confirm it's you" -------------------------------------------------------------------------------
// Each answers with plain text so a refusal is data and not a rejected promise: the .NET side turns it into its typed exception.

const geoWatches = new Map();
let geoNext = 1;
const US = '\u001f';

/** A position as text: latitude, longitude, accuracy, altitude, altitudeAccuracy, heading, speed (empty when null), time in ms. */
function geoText(p) {
  const c = p.coords, n = (v) => (v === null || v === undefined || Number.isNaN(v) ? '' : String(v));
  return [c.latitude, c.longitude, c.accuracy, n(c.altitude), n(c.altitudeAccuracy), n(c.heading), n(c.speed), p.timestamp].join(US);
}

/** An error as text: "E", the Geolocation API's code (0 when the page has no geolocation) and the message. */
function geoError(e) {
  return 'E' + US + (e && typeof e.code === 'number' ? e.code : 0) + US + (e && e.message ? e.message : '');
}

function geoOptions(high, timeoutMs, maxAgeMs) {
  const o = { enableHighAccuracy: high, maximumAge: maxAgeMs };
  if (timeoutMs >= 0) o.timeout = timeoutMs;
  return o;
}

/** navigator.geolocation.getCurrentPosition as a promise of text (see above). */
function geoCurrent(high, timeoutMs, maxAgeMs) {
  return new Promise((resolve) => {
    if (!navigator.geolocation) { resolve(geoError(null)); return; }
    navigator.geolocation.getCurrentPosition((p) => resolve(geoText(p)), (e) => resolve(geoError(e)), geoOptions(high, timeoutMs, maxAgeMs));
  });
}

/** navigator.geolocation.watchPosition; the callback gets each fix or error as text. Returns the id geoClear takes, or 0 without geolocation. */
function geoWatch(high, maxAgeMs, callback) {
  if (!navigator.geolocation) { callback(geoError(null)); return 0; }
  const id = geoNext++;
  geoWatches.set(id, navigator.geolocation.watchPosition((p) => callback(geoText(p)), (e) => callback(geoError(e)), geoOptions(high, -1, maxAgeMs)));
  return id;
}

function geoClear(id) {
  const w = geoWatches.get(id);
  if (w !== undefined) { navigator.geolocation.clearWatch(w); geoWatches.delete(id); }
}

/**
 * Opens the camera the way <input type=file capture> does (HTML Media Capture) and reads what it gave. Resolves with name, type and the bytes
 * through takeCapture, or with an empty text when the person backed out. Must start from a click or key press, like any file chooser.
 */
const captured = new Map();
let captureNext = 1;
function captureFile(video, front) {
  return new Promise((resolve) => {
    const input = document.createElement('input');
    input.type = 'file';
    input.accept = video ? 'video/*' : 'image/*';
    input.setAttribute('capture', front ? 'user' : 'environment');
    input.style.display = 'none';
    const done = (text) => { input.remove(); resolve(text); };
    input.addEventListener('cancel', () => done(''));
    input.addEventListener('change', async () => {
      const f = input.files && input.files[0];
      if (!f) { done(''); return; }
      const id = captureNext++;
      captured.set(id, new Uint8Array(await f.arrayBuffer()));
      done([id, f.name, f.type, f.size].join(US));
    });
    document.body.appendChild(input);
    input.click();
  });
}

/** The bytes of a capture, once; empty when the handle is gone. */
function takeCapture(id) {
  const b = captured.get(id) ?? new Uint8Array(0);
  captured.delete(id);
  return b;
}

/**
 * Sharing through the Web Share API. Files arrive one call at a time (shareStage) so their bytes cross the boundary once, then shareStaged
 * asks the browser. Answers "ok", "cancelled" (the person closed the sheet: AbortError) or "na:" and the reason (no API, an insecure page,
 * content the browser will not share, or no user activation).
 */
let shareFiles = [];
function shareStage(first, name, type, view) {
  if (first) shareFiles = [];
  shareFiles.push(new File([view.slice()], name, { type }));
}
async function shareStaged(title, text, url) {
  const files = shareFiles;
  shareFiles = [];
  if (typeof navigator.share !== 'function') {
    return 'na:' + (window.isSecureContext ? 'this browser has no Web Share API' : 'the Web Share API needs a secure page (https or localhost)');
  }
  const data = {};
  if (title) data.title = title;
  if (text) data.text = text;
  if (url) data.url = url;
  if (files.length) data.files = files;
  if (typeof navigator.canShare === 'function' && !navigator.canShare(data)) {
    return 'na:this browser cannot share ' + (files.length ? 'these files' : 'this content');
  }
  try {
    await navigator.share(data);
    return 'ok';
  } catch (e) {
    if (e && e.name === 'AbortError') return 'cancelled';
    if (e && e.name === 'NotAllowedError') return 'na:the browser shares only from a click or key press';
    return 'na:' + ((e && (e.message || e.name)) || 'the browser refused to share');
  }
}

/** Whether the browser has a platform authenticator that verifies the user (fingerprint, face, PIN): "success" or "unavailable". */
async function presenceAvailable() {
  try {
    return window.PublicKeyCredential && await PublicKeyCredential.isUserVerifyingPlatformAuthenticatorAvailable() ? 'success' : 'unavailable';
  } catch { return 'unavailable'; }
}

/**
 * Asks the platform authenticator to verify the user (WebAuthn userVerification "required"), by making a credential nothing keeps or
 * trusts: only the verification is wanted. Answers "success", "cancelled" (refused or dismissed) or "unavailable".
 */
async function presenceConfirm(reason, title) {
  if (!window.PublicKeyCredential || !navigator.credentials) return 'unavailable';
  const rnd = (n) => crypto.getRandomValues(new Uint8Array(n));
  try {
    const cred = await navigator.credentials.create({
      publicKey: {
        challenge: rnd(32),
        rp: { name: title || document.title || location.hostname },
        user: { id: rnd(16), name: reason, displayName: reason },
        pubKeyCredParams: [{ type: 'public-key', alg: -7 }, { type: 'public-key', alg: -257 }],
        authenticatorSelection: { authenticatorAttachment: 'platform', userVerification: 'required', residentKey: 'discouraged' },
        attestation: 'none',
        timeout: 120000,
      },
    });
    return cred ? 'success' : 'cancelled';
  } catch (e) {
    return e && e.name === 'NotAllowedError' ? 'cancelled' : 'unavailable';
  }
}

/** The browser prints the page: its own dialog, its own @media print layout; beforeprint and afterprint reach the page's listeners as for any page. */
function printPage() {
  window.print();
}

/** The browser owns page zoom. This is what it reports: the display's scale times the zoom the person chose. */
function devicePixelRatio() {
  return window.devicePixelRatio;
}

function emit(hostId, type, detail) {
  hosts.get(hostId)?.element.dispatchEvent(new CustomEvent(type, { detail, bubbles: true, composed: true }));
}

function emitJson(hostId, type, detailJson) {
  emit(hostId, type, JSON.parse(detailJson));
}

// The fetch .NET's host interface uses. A page replaces it with boot({ fetch }); the default sends the page's cookies.
let hostFetchFn = (input, init) => fetch(input, { credentials: 'include', ...init });

/** Runs one request for .NET and answers with JSON text: {status, statusText, headers, body}. Rejects only when no response arrived. */
async function hostFetch(method, url, headers, body) {
  const h = {};
  for (let i = 0; i + 1 < headers.length; i += 2) h[headers[i]] = headers[i + 1];
  const response = await hostFetchFn(url, { method, headers: h, body: body ?? undefined });
  const out = {};
  response.headers.forEach((value, name) => { out[name.toLowerCase()] = value; });
  return JSON.stringify({ status: response.status, statusText: response.statusText, headers: out, body: await response.text() });
}

const camel = (attribute) => attribute.replace(/-([a-z0-9])/g, (_, c) => c.toUpperCase());

function paramText(value) {
  if (value === null || value === undefined) return null;
  if (typeof value === 'boolean') return value ? 'true' : 'false';
  return String(value);
}

/** Registers a custom element class for a component that .NET defined. */
// A development build that was changed while it ran asks the page to build its components again from the changed code (see HotReload.cs).
// The runtime already holds the change, so the elements are mounted afresh in place; loading the page again would start a runtime
// from the assemblies on disk, which do not have it.
function reloadPage() {
  for (const host of [...hosts.values()]) host.element.remount?.();
}

// ---- Canvas 2D: .NET records the drawing of a component as commands (OneUI.Canvas); each frame arrives as JSON and is replayed on the element's own context.

const canvasState = new WeakMap(); // canvas element -> { images: Map(url -> HTMLImageElement), live: Map(id -> { obj, stops }) }

function canvasEnv(host, el) {
  let st = canvasState.get(el);
  if (st === undefined) { st = { images: new Map(), live: new Map() }; canvasState.set(el, st); }
  return st;
}

function pixelsCanvas(d) {
  const c = document.createElement('canvas');
  c.width = d.w; c.height = d.h;
  if (d.w > 0 && d.h > 0) {
    const bin = atob(d.b), bytes = new Uint8ClampedArray(bin.length);
    for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    c.getContext('2d').putImageData(new ImageData(bytes, d.w, d.h), 0, 0);
  }
  return c;
}

function canvasSource(host, el, s) {
  if (s === null) return null;
  if (s.k === 'e') return host.nodes.get(s.n) ?? null;
  if (s.k === 'u') {
    const st = canvasEnv(host, el);
    let img = st.images.get(s.u);
    if (img === undefined) { img = new Image(); img.src = s.u; st.images.set(s.u, img); }
    return img.complete && img.naturalWidth > 0 ? img : null;
  }
  return pixelsCanvas(s);
}

function canvasPaint(host, el, g, p) {
  if (p.k === 'c') return p.v;
  const live = canvasEnv(host, el).live;
  if (p.k === 'g') {
    // One real gradient per id, so a stop added after the style was set reaches every state that holds it, as in a page's own script.
    let entry = live.get('g' + p.i);
    if (entry === undefined) {
      const q = p.p;
      const grad = p.t === 'Linear' ? g.createLinearGradient(q[0], q[1], q[2], q[3])
        : p.t === 'Radial' ? g.createRadialGradient(q[0], q[1], q[2], q[3], q[4], q[5])
        : g.createConicGradient(q[0], q[1], q[2]);
      entry = { obj: grad, stops: 0 };
      live.set('g' + p.i, entry);
    }
    for (; entry.stops < p.s.length; entry.stops++) entry.obj.addColorStop(p.s[entry.stops][0], p.s[entry.stops][1]);
    return entry.obj;
  }
  let entry = live.get('p' + p.i);
  if (entry === undefined) {
    const img = canvasSource(host, el, p.src);
    if (img === null) return 'rgba(0,0,0,0)';
    const pat = g.createPattern(img, p.rep);
    if (pat === null) return 'rgba(0,0,0,0)';
    entry = { obj: pat };
    live.set('p' + p.i, entry);
  }
  if (p.m) entry.obj.setTransform(new DOMMatrix(p.m));
  return entry.obj;
}

function canvasPath(path, segs) {
  for (const c of segs) {
    const [op, a, b, c2, d, e, f, , nums] = c;
    switch (op) {
      case 'ClosePath': path.closePath(); break;
      case 'MoveTo': path.moveTo(a, b); break;
      case 'LineTo': path.lineTo(a, b); break;
      case 'BezierCurveTo': path.bezierCurveTo(a, b, c2, d, e, f); break;
      case 'QuadraticCurveTo': path.quadraticCurveTo(a, b, c2, d); break;
      case 'Arc': path.arc(a, b, c2, d, e, f === 1); break;
      case 'ArcTo': path.arcTo(a, b, c2, d, e); break;
      case 'Ellipse': path.ellipse(nums[0], nums[1], nums[2], nums[3], nums[4], nums[5], nums[6], nums[7] === 1); break;
      case 'Rect': path.rect(a, b, c2, d); break;
      case 'RoundRect': path.roundRect(a, b, c2, d, [{ x: nums[0], y: nums[1] }, { x: nums[2], y: nums[3] }, { x: nums[4], y: nums[5] }, { x: nums[6], y: nums[7] }]); break;
    }
  }
  return path;
}

const FILL_RULE = (t) => (t === 'evenodd' ? 'evenodd' : 'nonzero');

function replayCanvas(host, el, g, cmds) {
  for (const cmd of cmds) {
    const [op, a, b, c, d, e, f, text, nums, arg] = cmd;
    switch (op) {
      case 'ClosePath': g.closePath(); break;
      case 'MoveTo': g.moveTo(a, b); break;
      case 'LineTo': g.lineTo(a, b); break;
      case 'BezierCurveTo': g.bezierCurveTo(a, b, c, d, e, f); break;
      case 'QuadraticCurveTo': g.quadraticCurveTo(a, b, c, d); break;
      case 'Arc': g.arc(a, b, c, d, e, f === 1); break;
      case 'ArcTo': g.arcTo(a, b, c, d, e); break;
      case 'Ellipse': g.ellipse(nums[0], nums[1], nums[2], nums[3], nums[4], nums[5], nums[6], nums[7] === 1); break;
      case 'Rect': g.rect(a, b, c, d); break;
      case 'RoundRect': g.roundRect(a, b, c, d, [{ x: nums[0], y: nums[1] }, { x: nums[2], y: nums[3] }, { x: nums[4], y: nums[5] }, { x: nums[6], y: nums[7] }]); break;
      case 'BeginPath': g.beginPath(); break;
      case 'Save': g.save(); break;
      case 'Restore': g.restore(); break;
      case 'Reset': g.reset(); break;
      case 'Scale': g.scale(a, b); break;
      case 'Rotate': g.rotate(a); break;
      case 'Translate': g.translate(a, b); break;
      case 'Transform': g.transform(a, b, c, d, e, f); break;
      case 'SetTransform': g.setTransform(a, b, c, d, e, f); break;
      case 'SetGlobalAlpha': g.globalAlpha = a; break;
      case 'SetGlobalCompositeOperation': g.globalCompositeOperation = text; break;
      case 'SetFillStyle': g.fillStyle = canvasPaint(host, el, g, arg); break;
      case 'SetStrokeStyle': g.strokeStyle = canvasPaint(host, el, g, arg); break;
      case 'SetLineWidth': g.lineWidth = a; break;
      case 'SetLineCap': g.lineCap = text; break;
      case 'SetLineJoin': g.lineJoin = text; break;
      case 'SetMiterLimit': g.miterLimit = a; break;
      case 'SetLineDash': g.setLineDash(nums ?? []); break;
      case 'SetLineDashOffset': g.lineDashOffset = a; break;
      case 'SetShadowBlur': g.shadowBlur = a; break;
      case 'SetShadowColor': g.shadowColor = text; break;
      case 'SetShadowOffsetX': g.shadowOffsetX = a; break;
      case 'SetShadowOffsetY': g.shadowOffsetY = a; break;
      case 'SetFilter': g.filter = text; break;
      case 'SetImageSmoothingEnabled': g.imageSmoothingEnabled = a === 1; break;
      case 'SetImageSmoothingQuality': g.imageSmoothingQuality = text; break;
      case 'SetFont': g.font = text; break;
      case 'SetTextAlign': g.textAlign = text; break;
      case 'SetTextBaseline': g.textBaseline = text; break;
      case 'SetDirection': g.direction = text; break;
      case 'SetLetterSpacing': g.letterSpacing = text; break;
      case 'SetWordSpacing': g.wordSpacing = text; break;
      case 'SetFontKerning': g.fontKerning = text; break;
      case 'SetTextRendering': g.textRendering = text; break;
      case 'SetFontStretch': g.fontStretch = text; break;
      case 'SetFontVariantCaps': g.fontVariantCaps = text; break;
      case 'SetLang': g.lang = text; break;
      case 'UpdateGradient': canvasPaint(host, el, g, arg); break;
      case 'UpdatePattern': canvasPaint(host, el, g, arg); break;
      case 'DrawFocusIfNeeded': {
        const target = host.nodes.get(a);
        if (target !== undefined) { if (arg) g.drawFocusIfNeeded(canvasPath(new Path2D(), arg.segs), target); else g.drawFocusIfNeeded(target); }
        break;
      }
      case 'ClearRect': g.clearRect(a, b, c, d); break;
      case 'FillRect': g.fillRect(a, b, c, d); break;
      case 'StrokeRect': g.strokeRect(a, b, c, d); break;
      case 'Fill': g.fill(FILL_RULE(text)); break;
      case 'Stroke': g.stroke(); break;
      case 'Clip': g.clip(FILL_RULE(text)); break;
      case 'FillPath': g.fill(canvasPath(new Path2D(), arg.segs), FILL_RULE(text)); break;
      case 'StrokePath': g.stroke(canvasPath(new Path2D(), arg.segs)); break;
      case 'ClipPath': g.clip(canvasPath(new Path2D(), arg.segs), FILL_RULE(text)); break;
      case 'FillText': if (c === null) g.fillText(text, a, b); else g.fillText(text, a, b, c); break;
      case 'StrokeText': if (c === null) g.strokeText(text, a, b); else g.strokeText(text, a, b, c); break;
      case 'DrawImage': {
        const img = canvasSource(host, el, arg);
        if (img !== null) g.drawImage(img, ...nums);
        break;
      }
      case 'PutImageData': {
        const bin = atob(arg.b), bytes = new Uint8ClampedArray(bin.length);
        for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
        const img = new ImageData(bytes, arg.w, arg.h);
        if (nums) g.putImageData(img, a, b, nums[0], nums[1], nums[2], nums[3]); else g.putImageData(img, a, b);
        break;
      }
    }
  }
}

function canvasFrame(hostId, nodeId, width, height, reset, json, alpha, colorSpace, willReadFrequently, desynchronized) {
  const host = hosts.get(hostId);
  const el = host?.nodes.get(nodeId);
  if (el === undefined || typeof el.getContext !== 'function') return;
  // Setting the size is what resets a canvas (HTML Standard §4.12.5), the state included.
  if (reset) { el.width = width; el.height = height; }
  // The first getContext call fixes the context's attributes (HTML Standard §4.12.5.1).
  replayCanvas(host, el, el.getContext('2d', { alpha, colorSpace, willReadFrequently, desynchronized }), JSON.parse(json));
}

function canvasMeasure(hostId, nodeId, text, font, align, baseline, direction, letterSpacing, wordSpacing, fontKerning, textRendering, fontStretch, fontVariantCaps, lang) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  if (el === undefined || typeof el.getContext !== 'function') return [];
  const g = el.getContext('2d');
  g.save();
  g.font = font; g.textAlign = align; g.textBaseline = baseline; g.direction = direction;
  g.letterSpacing = letterSpacing; g.wordSpacing = wordSpacing;
  g.fontKerning = fontKerning; g.textRendering = textRendering; g.fontStretch = fontStretch; g.fontVariantCaps = fontVariantCaps; g.lang = lang;
  const m = g.measureText(text);
  g.restore();
  return [m.width, m.actualBoundingBoxLeft, m.actualBoundingBoxRight, m.actualBoundingBoxAscent, m.actualBoundingBoxDescent,
    m.fontBoundingBoxAscent, m.fontBoundingBoxDescent, m.emHeightAscent, m.emHeightDescent, m.hangingBaseline, m.alphabeticBaseline, m.ideographicBaseline];
}

// toDataURL answers at once; toBlob answers "type|base64", or "" for no blob (a bitmap with no pixels).
function canvasDataUrl(hostId, nodeId, type, quality) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  if (el === undefined || typeof el.toDataURL !== 'function') return '';
  return Number.isNaN(quality) ? el.toDataURL(type) : el.toDataURL(type, quality);
}

function canvasBlob(hostId, nodeId, type, quality) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  if (el === undefined || typeof el.toBlob !== 'function') return Promise.resolve('');
  return new Promise((resolve) => {
    el.toBlob(async (blob) => {
      if (blob === null) { resolve(''); return; }
      const bytes = new Uint8Array(await blob.arrayBuffer());
      let bin = '';
      for (let i = 0; i < bytes.length; i += 0x8000) bin += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
      resolve(blob.type + '|' + btoa(bin));
    }, type, Number.isNaN(quality) ? undefined : quality);
  });
}

function canvasPixels(hostId, nodeId, x, y, w, h) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  if (el === undefined || typeof el.getContext !== 'function') return [];
  return Array.from(el.getContext('2d').getImageData(x, y, w, h).data);
}

// Media elements for OneUI's MediaElement: the state as numbers (the order of MediaState, then three counted lists of time ranges), and the
// commands by their MediaCommand number.
function ranges(list) {
  const out = [list.length];
  for (let i = 0; i < list.length; i++) out.push(list.start(i), list.end(i));
  return out;
}

function mediaState(hostId, nodeId) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  if (!(el instanceof HTMLMediaElement)) return [];
  return [el.currentTime, Number.isFinite(el.duration) ? el.duration : 0, el.paused ? 1 : 0, el.ended ? 1 : 0, el.seeking ? 1 : 0, el.volume, el.muted ? 1 : 0,
    el.playbackRate, el.loop ? 1 : 0, el.readyState, el.videoWidth || 0, el.videoHeight || 0, el.error ? el.error.code : 0, document.fullscreenElement === el ? 1 : 0,
    document.pictureInPictureElement === el ? 1 : 0, el.defaultPlaybackRate, el.preservesPitch ? 1 : 0, el.disablePictureInPicture ? 1 : 0, el.networkState,
    ...ranges(el.buffered), ...ranges(el.seekable), ...ranges(el.played)];
}

function mediaSource(hostId, nodeId) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  return el instanceof HTMLMediaElement ? el.currentSrc : '';
}

function mediaCanPlay(hostId, nodeId, type) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  return el instanceof HTMLMediaElement ? el.canPlayType(type) : '';
}

function mediaControl(hostId, nodeId, command, value) {
  const el = hosts.get(hostId)?.nodes.get(nodeId);
  if (!(el instanceof HTMLMediaElement)) return false;
  // A refused play (no user gesture yet) leaves the element paused; the caller reads that from its state, so the rejection is not an unhandled one.
  const quiet = (p) => { if (p && typeof p.catch === 'function') p.catch(() => {}); };
  switch (command) {
    case 0: quiet(el.play()); return true;
    case 1: el.pause(); return true;
    case 2: el.load(); return true;
    case 3: el.currentTime = value; return true;
    case 4: el.volume = value; return true;
    case 5: el.muted = value !== 0; return true;
    case 6: el.playbackRate = value; return true;
    case 7: el.loop = value !== 0; return true;
    case 8: if (el.tagName !== 'VIDEO' || typeof el.requestFullscreen !== 'function') return false; quiet(el.requestFullscreen()); return true;
    case 9: if (document.fullscreenElement === null) return false; quiet(document.exitFullscreen()); return true;
    // The request is a promise: what the browser refuses later (no user gesture, no support) shows in PictureInPicture and as no event.
    case 10:
      if (el.tagName !== 'VIDEO' || !document.pictureInPictureEnabled || el.disablePictureInPicture || typeof el.requestPictureInPicture !== 'function') return false;
      quiet(el.requestPictureInPicture());
      return true;
    case 11: if (document.pictureInPictureElement !== el) return false; quiet(document.exitPictureInPicture()); return true;
    case 12: el.defaultPlaybackRate = value; return true;
    case 13: el.preservesPitch = value !== 0; return true;
    case 14: el.disablePictureInPicture = value !== 0; return true;
    case 15: if (typeof el.fastSeek === 'function') el.fastSeek(value); else el.currentTime = value; return true;
    default: return false;
  }
}

function define(tag, shadow, attributes) {
  const props = attributes.map((attribute) => [attribute, camel(attribute)]);

  class OneUIElement extends HTMLElement {
    static get observedAttributes() { return attributes; }

    #host = null;
    #props = new Map(); // attribute -> property value set before the element mounted, or since

    constructor() {
      super();
      if (shadow) this.attachShadow({ mode: 'open' });
    }

    /** Unmounts the element's component and mounts a new one made from the current code; the element keeps its attributes and properties. */
    remount() {
      const host = this.#host;
      if (host === null) return;
      this.#teardown(host);
      this.#mount();
    }

    #teardown(host) {
      this.#host = null;
      dotnet.Unmount(host.id);
      dotnet.Destroy(host.id);
      // The window and the document outlive the element: its listeners on them go with it.
      for (const id of [WINDOW, DOCUMENT]) {
        for (const [type, fn] of host.listeners.get(id) ?? []) listenTarget(host.node(id), type).removeEventListener(type, fn);
        host.listeners.delete(id);
      }
      hosts.delete(host.id);
      if (host.shadow) host.root.adoptedStyleSheets = [];
      else this.replaceChildren();
    }

    #mount() {
      const id = nextHost++;
      const root = shadow ? this.shadowRoot : this;
      const host = new Host(id, this, root, shadow);
      hosts.set(id, host);
      this.#host = host;
      if (shadow && 'adoptedStyleSheets' in root) root.adoptedStyleSheets = [adoptable(':host{display:block}')];
      if (shadow) root.replaceChildren();
      dotnet.Create(tag, id);
      for (const [attribute] of props) {
        if (this.#props.has(attribute)) dotnet.SetParam(id, attribute, paramText(this.#props.get(attribute)));
        else if (this.hasAttribute(attribute)) dotnet.SetParam(id, attribute, this.getAttribute(attribute));
      }
      dotnet.Mount(id);
    }

    connectedCallback() {
      // A property set on the element before the class was defined shadows the accessor; move it back through the accessor.
      for (const [, prop] of props) {
        if (Object.prototype.hasOwnProperty.call(this, prop)) {
          const v = this[prop];
          delete this[prop];
          this[prop] = v;
        }
      }
      if (this.#host !== null) return;
      this.#mount();
    }

    disconnectedCallback() {
      // Moving an element in the DOM disconnects and reconnects it in one task; only unmount if it stays out.
      queueMicrotask(() => {
        const host = this.#host;
        if (host === null || this.isConnected) return;
        this.#teardown(host);
      });
    }

    attributeChangedCallback(name, _old, value) {
      this.#props.delete(name);
      if (this.#host !== null) dotnet.SetParam(this.#host.id, name, value);
    }

    // One accessor per mapped attribute. They sit in a static block so they can reach the private fields.
    static {
      for (const [attribute, prop] of props) {
        Object.defineProperty(this.prototype, prop, {
          configurable: true,
          enumerable: true,
          get() { return this.#props.has(attribute) ? this.#props.get(attribute) : this.getAttribute(attribute); },
          set(value) {
            this.#props.set(attribute, value);
            if (this.#host !== null) dotnet.SetParam(this.#host.id, attribute, paramText(value));
          },
        });
      }
    }
  }

  customElements.define(tag, OneUIElement);
}

// ---- history and storage (router, settings) ----

function historyLocation() {
  const id = history.state && Number.isInteger(history.state.oneappId) ? history.state.oneappId : 0;
  return id + ' ' + location.pathname + location.search;
}
function historyPush(id, url) { history.pushState({ oneappId: id }, '', url); }
function historyReplace(id, url) { history.replaceState({ oneappId: id }, '', url); }
function historyGo(delta) { history.go(delta); }
let popListener = null;
function historyListen(on) {
  if (on && popListener === null) {
    popListener = () => dotnet.HistoryPopped(history.state && Number.isInteger(history.state.oneappId) ? history.state.oneappId : 0, location.pathname + location.search);
    window.addEventListener('popstate', popListener);
  } else if (!on && popListener !== null) {
    window.removeEventListener('popstate', popListener);
    popListener = null;
  }
}
function setTitle(title) { document.title = title; }
function storageGet(key) { return window.localStorage.getItem(key); }
function storageSet(key, value) { window.localStorage.setItem(key, value); }

/**
 * Loads the .NET runtime, connects it to this module and runs the app's Main, which registers its components. Call once.
 * @param {{runtime?: string, fetch?: typeof fetch, onCommit?: (c: {host: number, sequence: number, ops: number, bytes: number, ms: number}) => void}} [options]
 *   `runtime` is the URL of dotnet.js; the default is `_framework/dotnet.js` next to this module. `onCommit` is called after each commit
 *   is applied with its size and the milliseconds the DOM work took. `fetch` is what the app's host interface calls (default: the browser's `fetch` with credentials included).
 */
export async function boot(options = {}) {
  onCommit = options.onCommit ?? null;
  if (options.fetch) hostFetchFn = options.fetch;
  const url = options.runtime ?? new URL('./_framework/dotnet.js', import.meta.url).href;
  const { dotnet: loader } = await import(url);
  const runtime = await loader.create();
  runtime.setModuleImports('oneui-bridge', {
    define, apply, canvasFrame, canvasMeasure, canvasPixels, canvasDataUrl, canvasBlob, mediaState, mediaSource, mediaCanPlay, mediaControl, emit, emitJson, hostFetch, nodeOf, hostElement, hostRoot, hasNode, isFullscreen, setFullscreen, printPage, devicePixelRatio, takeFile, geoCurrent, geoWatch, geoClear, captureFile, takeCapture, shareStage, shareStaged, presenceAvailable, presenceConfirm, queryRect, queryViewport, queryScroll, queryTabbable, queryActive, queryContains, queryInert, queryElementState, startTimer, stopTimer, reloadPage, historyLocation, historyPush, historyReplace, historyGo, historyListen, setTitle, storageGet, storageSet,
  });
  const exports = await runtime.getAssemblyExports('OneApp.Browser.dll');
  dotnet = exports.OneApp.Browser.Internal.Exports;
  await runtime.runMain();
}
