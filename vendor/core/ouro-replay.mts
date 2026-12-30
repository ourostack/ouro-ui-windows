// Ouro HX's behaviour cases: a component spec's `behaviour` gives a starting state and a sequence of inputs, each with
// its origin (pointer, keyboard or assistive technology), and says what must follow each: the state an agent reads,
// the events the app hears, where focus lands and what is announced. Each kit replays the cases in its own toolkit,
// with no shared rendering code, and compares what it observed with what the case says, with this comparison. The
// page is standard/hx/behaviour.md and the decision docs/decisions/2026-12-13-behaviour-cases.md;
// standard/hx/replay.cases.json holds the cases every kit's copy of the comparison passes.
//
// It imports nothing, and ships as dist/hx/ouro-replay.mts for kits and apps to vendor. A kit in another language
// ports it and passes the cases.

/** How an input arrives: the action model's PRESS_ORIGINS (src/actions.mts), in its order; test/replay.test.mts keeps them equal. */
export const INPUT_ORIGINS = ["pointer", "keyboard", "assistive-technology"] as const;
export type InputOrigin = (typeof INPUT_ORIGINS)[number];

/** The keys a case presses, by their UI Events `code` names, and Shift+Tab: the same-screen journeys' JOURNEY_KEYS (src/same-screen.mts), which test/replay.test.mts keeps equal. */
export const REPLAY_KEYS = ["Tab", "Shift+Tab", "Enter", "Space", "Escape", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight"] as const;

/** Why a panel closed, as its close event says. Assistive technology's dismiss closes it with `escape`. */
export const CLOSE_REASONS = ["escape", "close-button", "outside-press", "drag"] as const;

/** What an agent reads about a component that an input can change, in the order they are compared. */
export const STATE_KEYS = ["checked", "expanded", "open", "value"] as const;

/** A node of the case's agent tree, or the opener, by its role and name. */
export interface NodeTarget {
  role: string;
  name: string;
}

/** Something in a slot: the item `name` names, or with no name the first stop the app put in the slot. */
export interface SlotTarget {
  slot: string;
  name?: string;
}

/** Something the case renders, which an input presses or focus lands on. */
export type ReplayTarget = NodeTarget | SlotTarget;

/**
 * One input and its origin. A key goes where focus is. A touch drag starts in a slot's scroll viewport. A press lands on a target, and a pointer can also press
 * `outside` the component, such as on a dialog's backdrop. Assistive technology's dismiss is the platform's own: VoiceOver's
 * escape, Android's dismiss action, and where a platform has none, the Escape key its screen reader passes on.
 */
export type ReplayInput =
  | { origin: "keyboard"; key: string }
  | { origin: "pointer"; press: ReplayTarget | "outside" }
  | { origin: "pointer"; drag: { target: { slot: string }; direction: "down"; distance: 0.8; durationMs: 200; scroll: "top" } }
  | { origin: "assistive-technology"; press: ReplayTarget }
  | { origin: "assistive-technology"; dismiss: true };

/** What an agent reads: whether it is on, whether its list is open, whether it is showing, and the words of its value. */
export interface ReplayState {
  checked?: boolean;
  expanded?: boolean;
  open?: boolean;
  value?: string;
}

/** An event the app hears, by its name in the spec's `events`, with what it carries: a change's value, a close's reason, a press's origin. */
export interface FiredEvent {
  event: string;
  value?: string | boolean;
  reason?: string;
  origin?: string;
}

/** What must follow a step. */
export interface ReplayThen {
  /** What an agent reads after it; a key left out isn't compared. */
  state?: ReplayState;
  /** Every event the app hears during it, in order. */
  fires: readonly FiredEvent[];
  /** Where focus is after it. Left out, it isn't compared: a pointer and assistive technology move focus differently on each platform. */
  focus?: ReplayTarget;
  /** The words announced during it beyond what the focused node reads of itself, in order: a panel's title and description as it opens, and an announcement's or a live region's words. */
  announce: readonly string[];
}

export interface BehaviourStep {
  input: ReplayInput;
  then: ReplayThen;
}

/** One entry of a component spec's `behaviour`. */
export interface BehaviourCase {
  id: string;
  start: {
    /** The spec case the kit renders, by its id. */
    case: string;
    /** A control the kit renders before the component, which opens it. */
    opener?: NodeTarget;
    /** Where the start differs from the case, such as a panel its opener hasn't opened yet. */
    state?: ReplayState;
    /** Where focus is before the first input; left out, nothing has focus. */
    focus?: ReplayTarget;
  };
  steps: readonly BehaviourStep[];
}

/** What a kit observed after one step, read from its platform: the state an agent reads, the events the app heard, where focus is (null when nothing has it) and what was announced. */
export interface StepObservation {
  state: ReplayState;
  fires: readonly FiredEvent[];
  focus: ReplayTarget | null;
  announce: readonly string[];
}

/** What can differ, in the order a step's are compared. `step` is a step the kit has no observation for, or an observation of a step the case doesn't have. */
export type ReplayField = "step" | "state" | "fires" | "focus" | "announce";

/** One way what a kit observed differs from what the case says. */
export interface ReplayDifference {
  /** The step, counted from 1. */
  step: number;
  field: ReplayField;
  /** For `state`, the key that differs. */
  key?: (typeof STATE_KEYS)[number];
}

const FIRED_KEYS = ["value", "reason", "origin"] as const;

function sameTarget(want: ReplayTarget, got: ReplayTarget | null): boolean {
  if (!got) return false;
  if ("slot" in want) return "slot" in got && got.slot === want.slot && (got.name ?? null) === (want.name ?? null);
  return !("slot" in got) && got.role === want.role && got.name === want.name;
}

/** An event matches when its name is the same and so is everything the case says it carries; what the case leaves out isn't compared. */
const sameFired = (want: FiredEvent, got: FiredEvent) => want.event === got.event && FIRED_KEYS.every((k) => want[k] === undefined || want[k] === got[k]);
const sameFires = (want: readonly FiredEvent[], got: readonly FiredEvent[]) => want.length === got.length && want.every((w, i) => sameFired(w, got[i]!));
const sameList = (a: readonly unknown[], b: readonly unknown[]) => a.length === b.length && a.every((x, i) => x === b[i]);

/**
 * Every way what a kit observed differs from what the case says, step by step. Each step's are compared in
 * ReplayField's order: the state keys the case gives, in STATE_KEYS' order; the events, as a list in order; focus,
 * when the case gives it; and the announced words, as a list in order. A step with no observation, or an observation
 * with no step, is a `step` difference.
 */
export function replayDifferences(c: { steps: readonly BehaviourStep[] }, observed: readonly StepObservation[]): ReplayDifference[] {
  const out: ReplayDifference[] = [];
  for (let i = 0; i < Math.max(c.steps.length, observed.length); i++) {
    const step = i + 1;
    const want = c.steps[i]?.then;
    const got = observed[i];
    if (!want || !got) {
      out.push({ step, field: "step" });
      continue;
    }
    for (const key of STATE_KEYS) if (want.state?.[key] !== undefined && got.state[key] !== want.state[key]) out.push({ step, field: "state", key });
    if (!sameFires(want.fires, got.fires)) out.push({ step, field: "fires" });
    if (want.focus && !sameTarget(want.focus, got.focus)) out.push({ step, field: "focus" });
    if (!sameList(want.announce, got.announce)) out.push({ step, field: "announce" });
  }
  return out;
}

const saidTarget = (t: ReplayTarget | null): string => {
  if (!t) return "nothing";
  if ("slot" in t) return t.name === undefined ? `the first stop in slot ${t.slot}` : `${JSON.stringify(t.name)} in slot ${t.slot}`;
  return `the ${t.role} ${JSON.stringify(t.name)}`;
};

/** An input as words, such as `Escape on the keyboard` or `a pointer press on the checkbox "Wi-Fi"`. */
export function inputWords(input: ReplayInput): string {
  if ("key" in input) return `${input.key} on the keyboard`;
  if ("dismiss" in input) return "an assistive-technology dismiss";
  if ("drag" in input) return `a touch drag down in slot ${input.drag.target.slot}`;
  if (input.press === "outside") return "a pointer press outside the component";
  return `${input.origin === "pointer" ? "a pointer" : "an assistive-technology"} press on ${saidTarget(input.press)}`;
}

const saidFired = (f: FiredEvent) => {
  const carries = FIRED_KEYS.filter((k) => f[k] !== undefined).map((k) => `${k} ${JSON.stringify(f[k])}`);
  return carries.length ? `${f.event} with ${carries.join(" and ")}` : f.event;
};
const saidFires = (fires: readonly FiredEvent[]) => (fires.length ? fires.map(saidFired).join(", then ") : "nothing");
const saidWords = (words: readonly string[]) => (words.length ? words.map((w) => JSON.stringify(w)).join(", then ") : "nothing");
const saidState = (key: string, value: unknown) => (value === undefined ? `no ${key}` : `${key} ${JSON.stringify(value)}`);

function sentence(d: ReplayDifference, c: { steps: readonly BehaviourStep[] }, observed: readonly StepObservation[]): string {
  const want = c.steps[d.step - 1];
  if (d.field === "step") {
    if (!want) return `Step ${d.step} was observed, but the case has ${c.steps.length} ${c.steps.length === 1 ? "step" : "steps"}. Fix: replay only the case's steps.`;
    return `Step ${d.step} (${inputWords(want.input)}) has no observation. Fix: replay every step of the case, in order, and observe after each.`;
  }
  const got = observed[d.step - 1]!;
  const after = `After step ${d.step} (${inputWords(want!.input)})`;
  const then = want!.then;
  if (d.field === "state") return `${after}, an agent reads ${saidState(d.key!, got.state[d.key!])}, where the case wants ${saidState(d.key!, then.state?.[d.key!])}. Fix: make the input change what the component reports to assistive technology as the spec says.`;
  if (d.field === "fires") return `${after}, the app hears ${saidFires(got.fires)}, where the case wants ${saidFires(then.fires)}. Fix: report exactly these events to the app, in order, with what each carries.`;
  if (d.field === "focus") return `${after}, focus is on ${saidTarget(got.focus)}, where the case wants ${saidTarget(then.focus ?? null)}. Fix: move focus as the spec's accessibility.keyboard says (claims focus.order and focus.returns).`;
  return `${after}, it announced ${saidWords(got.announce)}, where the case wants ${saidWords(then.announce)}. Fix: announce a panel's title and description as it opens, and otherwise only what the case says.`;
}

/** What differs, as sentences a developer reads, one for each difference, in order, each with its fix. Empty when the kit observed what the case says. */
export function replayProblems(c: { steps: readonly BehaviourStep[] }, observed: readonly StepObservation[]): string[] {
  return replayDifferences(c, observed).map((d) => sentence(d, c, observed));
}

/**
 * The line a kit prints for each case it replays, which the cross-kit grid reads from its CI log:
 * `behaviour <spec>/<case id>: pass`, or `FAIL:` with the first problem and how many more there are.
 */
export function replayLine(spec: string, id: string, problems: readonly string[]): string {
  if (!problems.length) return `behaviour ${spec}/${id}: pass`;
  const more = problems.length - 1;
  return `behaviour ${spec}/${id}: FAIL: ${problems[0]}${more ? ` (${more} more)` : ""}`;
}
