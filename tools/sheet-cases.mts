// Checks what UI Automation read from an open Sheet against the case in core's spec.
interface Rect { x: number; y: number; width: number; height: number }
interface Node { automationId: string; name: string; children: Node[] }
interface Panel { tree: Node; bounds?: { sheet: Rect; host: Rect } | null }
interface SheetCase { props: { side?: string }; slots?: Record<string, string> }

const under = (node: Node): Node[] => [node, ...node.children.flatMap(under)];

export function sheetCaseProblems(c: SheetCase, panel: Panel | undefined, defaultSide?: string): string[] {
  if (!panel) return ["the open sheet was not read"];
  const problems: string[] = [];
  const { sheet, host } = panel.bounds ?? {};
  const valid = (r: Rect | undefined): r is Rect => Boolean(r && [r.x, r.y, r.width, r.height].every(Number.isFinite) && r.width > 0 && r.height > 0);
  if (!valid(sheet) || !valid(host)) problems.push("the sheet or viewport bounds were not read");
  else {
    const near = (a: number, b: number) => Math.abs(a - b) <= 2;
    const within = sheet.x >= host.x - 2 && sheet.y >= host.y - 2 && sheet.x + sheet.width <= host.x + host.width + 2 && sheet.y + sheet.height <= host.y + host.height + 2;
    const horizontal = within && near(sheet.x, host.x) && near(sheet.x + sheet.width, host.x + host.width);
    const vertical = within && near(sheet.y, host.y) && near(sheet.y + sheet.height, host.y + host.height);
    const side = horizontal === vertical ? undefined : horizontal
      ? near(sheet.y, host.y) ? "top" : near(sheet.y + sheet.height, host.y + host.height) ? "bottom" : undefined
      : near(sheet.x, host.x) ? "left" : near(sheet.x + sheet.width, host.x + host.width) ? "right" : undefined;
    const expected = c.props.side ?? defaultSide;
    if (!expected || side !== expected) problems.push(`side ${side ?? "not measurable"}, expected ${expected ?? "not specified in the spec"}`);
  }
  const nodes = under(panel.tree);
  for (const [slot, words] of Object.entries(c.slots ?? {})) {
    // A slot of several controls, such as a list's rows, says its words across them: slot.content, slot.content.2 and on.
    const found = nodes.filter((n) => n.automationId === `slot.${slot}` || n.automationId.startsWith(`slot.${slot}.`));
    if (found.map((n) => n.name).join(", ") !== words)
      problems.push(`${slot} reads ${found.map((n) => JSON.stringify(n.name)).join(", ") || "nothing"}, expected ${JSON.stringify(words)}`);
  }
  return problems;
}
