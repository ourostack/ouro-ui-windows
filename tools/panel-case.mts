// Whether a panel at the real window is the one its spec case gives: a pane with the case's name, the headings and the
// buttons the case lists, in order, and focus as it says. Controls in the case's slots are the app's own, so they aren't
// compared here; focus.order counts them.

export interface PanelNode { automationId: string; role: string; name: string; states: string[]; focusable: boolean; children: PanelNode[] }
export interface PanelCase { id: string; agent: { role: string; name: string; focusable: boolean; children?: { role: string; name: string }[] } }

const under = (node: PanelNode): PanelNode[] => node.children.flatMap((n) => [n, ...under(n)]);
const list = (parts: { role: string; name: string }[]) => parts.map((p) => `${p.role} "${p.name}"`).join(", ") || "nothing";

export function panelProblems(c: PanelCase, tree: PanelNode | undefined): string[] {
  if (!tree) return [`${c.id} was never read`];
  const { agent } = c;
  const parts = under(tree).flatMap((n) =>
    n.states.some((s) => s.startsWith("heading ")) ? [{ role: "heading", name: n.name }]
    : n.role === "Button" && !n.automationId.startsWith("slot.") ? [{ role: "button", name: n.name }]
    : []);
  return [
    ...(agent.role === "group" && tree.role === "Pane" ? [] : [`${c.id} is a ${tree.role}, not the pane its spec's ${agent.role} is here`]),
    ...(tree.name === agent.name ? [] : [`${c.id} is named "${tree.name}", not "${agent.name}"`]),
    ...(tree.focusable === agent.focusable ? [] : [`${c.id} ${tree.focusable ? "takes" : "doesn't take"} focus`]),
    ...(list(parts) === list(agent.children ?? []) ? [] : [`${c.id} reads ${list(parts)}, not ${list(agent.children ?? [])}`]),
  ];
}
