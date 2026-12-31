// Drives NVDA, through Guidepup, over Ouro Shop and records what it says (CI job `nvda`). The app is already running, on the tables page, or with the argument
// `dialog` or `select` on the behaviour page, at the start of a case of that component, with `list` on the journey page,
// or with `ring` on the ring-tab fixture with focus on Start. Each case prints one `NVDA case` line; the log goes to $EV.
import { nvda } from "@guidepup/guidepup";
import { mkdirSync, writeFileSync } from "node:fs";

const page = process.argv[2] ?? "table";
const ev = process.env.EV ?? "evidence";
mkdirSync(ev, { recursive: true });
const pause = (ms: number) => new Promise((r) => setTimeout(r, ms));
const log: { step: string; spoken: string[] }[] = [];
let seen = 0;
let pressErrors = 0;

/** Presses a key and returns what NVDA said since the last call. */
async function press(key: string): Promise<string[]> {
  try {
    // Guidepup keeps only the first phrase after a key unless asked for all of them.
    await nvda.press(key, { capture: true });
  } catch (error) {
    pressErrors++;
    log.push({ step: key, spoken: [`ERROR ${(error as Error).message}`] });
    console.log(`NVDA ${key}: ERROR ${(error as Error).message}`);
    return [];
  }
  return listen(key);
}

/** What NVDA has said since the last call, after giving it time to finish. */
async function listen(step = "listen"): Promise<string[]> {
  await pause(900);
  const all = await nvda.spokenPhraseLog();
  const fresh = all.slice(seen);
  seen = all.length;
  log.push({ step, spoken: fresh });
  console.log(`NVDA ${step}: ${JSON.stringify(fresh)}`);
  return fresh;
}

await nvda.start();
try {
  await pause(4000);
  seen = (await nvda.spokenPhraseLog()).length;
  const heard: string[] = [];
  let failed = 0;
  const judge = (name: string, ok: boolean, expected: string) => {
    if (!ok) failed++;
    console.log(`NVDA case ${name}: ${ok ? "PASS" : "FAIL"} expected ${expected}`);
  };
  if (page === "dialog") {
    // As the dialog opens, a person hears its title, then its line, then the control focus is on, each once.
    for (let i = 0; i < 10 && !heard.some((p) => p.startsWith("Edit, button")); i++) heard.push(...(await press("Tab")));
    const opened = (await press("Enter")).concat(await listen()).join(" | ");
    const parts = ["Edit recipe", "Change the name or steps.", "Name field"];
    const at = parts.map((p) => opened.indexOf(p));
    judge("dialog opens", at.every((n, i) => n >= 0 && (i === 0 || n > at[i - 1]!)), `${JSON.stringify(parts)}, in that order`);
    judge("dialog says its line once", opened.split(parts[1]!).length === 2, `${JSON.stringify(parts[1])} once`);
  } else if (page === "select") {
    // A person hears what is chosen, apart from the error "Main is full.", which has the same word in it.
    for (let i = 0; i < 10 && !heard.some((p) => p.includes("Course")); i++) heard.push(...(await press("Tab")));
    judge("select says its choice", /\bMain\b(?! is full)/.test(heard.at(-1) ?? ""), '"Main", the chosen option');
  } else if (page === "ring") {
    // Tab lands on the ring's chosen size, and Down and Up choose the next and the one before, each said as it is chosen.
    const said = (spoken: string[], size: string) => spoken.some((p) => new RegExp(`(^|[^A-Z])${size}([^A-Z]|$)`).test(p));
    const entered = await press("Tab");
    judge("Tab to the ring says its name and the chosen size", said(entered, "M") && entered.some((p) => p.includes("Size")), '"Size" and "M"');
    judge("Down chooses the next size and says it", said(await press("Down"), "L"), '"L"');
    judge("Up chooses the one before and says it", said(await press("Up"), "M"), '"M"');
  } else if (page === "ideas") {
    const question = (await press("Enter")).concat(await listen()).join(" | ");
    judge("idea question says what it means", question.includes("Is this what you meant") && question.includes("shopping list grouped by aisle"), "the question and the drawing's words");
    const paper = await press("Escape");
    judge("idea paper is named", paper.some((p) => p.includes("Your idea")), '"Your idea"');
    const action = await press("Tab");
    judge("idea row action names its idea", action.some((p) => p.includes("Is this what you meant") && p.includes("Group my groceries by aisle")), "the question and its idea");
    let row = action;
    for (let i = 0; i < 8 && !row.some((p) => p.includes("Add ingredients from a recipe") && p.includes("button")); i++)
      row = await press("Tab");
    await press("Enter");
    const detail: string[] = [];
    for (let i = 0; i < 8 && !detail.some((p) => p.includes("Report this")); i++) detail.push(...await press("Tab"));
    judge("another idea names its actions", ["I want this", "Report this"].every((name) =>
      detail.some((p) => p.includes(name) && p.includes("Add ingredients from a recipe"))), "want and report, each with its idea");
    await press("Escape");
    let takeBack: string[] = [];
    for (let i = 0; i < 10 && !takeBack.some((p) => p.includes("Take back my ideas")); i++) takeBack = await press("Tab");
    const confirmation = (await press("Enter")).concat(await listen()).join(" | ");
    judge("taking back says what it removes", confirmation.includes("Keep them") && confirmation.includes("everything you've sent") &&
      confirmation.includes("everything you said you want"), "the consequence and the safe choice");
    judge("Escape leaves ideas in place", (await press("Escape")).some((p) => p.includes("Take back my ideas")), "the original action");
  } else if (page === "list") {
    // A row is a list item, a button and its words to UI Automation, all with the same name; a person who presses Tab to it hears that name once.
    for (let i = 0; i < 10 && !heard.some((p) => p.includes("Braised short ribs")); i++) heard.splice(0, heard.length, ...(await press("Tab")));
    judge("Tab to the first row says its title once", heard.join(" | ").split("Braised short ribs").length === 2, '"Braised short ribs" once');
    judge("Tab to the next row says its title once", (await press("Tab")).join(" | ").split("Lemon orzo").length === 2, '"Lemon orzo" once');
  } else {
  const cases: { name: string; expect: string }[] = [
    { name: "column header", expect: "Serves, header item" },
    { name: "sorted column", expect: "Serves, sorted descending, header item" },
    { name: "row name", expect: "Herb salad, button" },
  ];
  const rows = [
    { name: "Braised short ribs", position: "1 of 2", spoken: "" },
    { name: "Herb salad", position: "2 of 2", spoken: "" },
  ];
  // One pass of Tab through the page; a case passes when any phrase NVDA spoke contains its text, in any order.
  for (let i = 0; i < 40 && !(cases.every((c) => heard.some((p) => p.includes(c.expect))) && rows.every((r) => r.spoken)); i++) {
    const spoken = await press("Tab");
    heard.push(...spoken);
    for (const row of rows)
      if (spoken.some((p) => p.includes(`${row.name}, button`))) row.spoken = spoken.join(" | ");
  }
  for (const c of cases) judge(c.name, heard.some((p) => p.includes(c.expect)), JSON.stringify(c.expect));
  for (const row of rows) judge(`${row.name} row position`, row.spoken.includes(row.position), `${JSON.stringify(row.name)} and ${JSON.stringify(row.position)} on the same Tab`);
  }
  if (pressErrors) {
    console.log(`NVDA did not answer ${pressErrors} key presses`);
    failed++;
  }
  if (failed) process.exitCode = 1;
} finally {
  writeFileSync(`${ev}/nvda-${page}.json`, JSON.stringify({ log, all: await nvda.spokenPhraseLog().catch(() => []) }, null, 2));
  await nvda.stop();
}
