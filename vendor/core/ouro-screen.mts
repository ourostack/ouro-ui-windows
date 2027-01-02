export const SCREEN_VERSION = 0;

// Ouro's screen parts: what an app's own code may put on its own screen, and what each part tells the app a person did.
// SCREEN_VERSION above is 0 while this is a preview: it can change without notice until an app has shipped with it on
// iPhone, Android and the web. Decision: docs/decisions/2026-12-29-screen-components.md.
//
// Every name here has a dot: `Screen.` for Ouro's, `App.` for an app's own. No agent's catalog may hold one
// (`agentCatalogProblems` in composed.mts), so an agent's card can never draw a part of the app around it.
//
// It imports only composed.mts. Apps vendor it from a release as `ouro-screen.mts`, beside `ouro-composed.mts`.

import { COMPONENTS, INPUT_COMPONENTS, isObj, localComponentProblems, nameFault, own, PRESS_ORIGINS, tooNestedAt, validateTree, type ComponentSpec, type ComposedNode, type PressOrigin, type TreeProblem } from "./ouro-composed.mts";

// ---------------------------------------------------------------------------------------------------------------
// The parts
// ---------------------------------------------------------------------------------------------------------------

/** One field an event sends with it. */
export interface ScreenEventField {
  description: string;
  type: "string" | "strings" | "boolean" | "number";
  /** Its text names something on the screen now: "children" for the ids of the part's own children, or one of the part's `strings` props. */
  names?: string;
  /** With `names`, for `strings`: every one of them exactly once, as a new order is. */
  all?: boolean;
}

export interface ScreenEvent {
  description: string;
  /** Every field it sends, all of them each time. Left out, it sends none. */
  value?: Readonly<Record<string, ScreenEventField>>;
}

export interface ScreenPart extends ComponentSpec {
  /** What a person can do to it, by name. Left out, it only shows things. */
  events?: Readonly<Record<string, ScreenEvent>>;
  /** The `string` prop a screen reader speaks for it, unless the node has an `@label`. A part with events, or that covers, has one. */
  namedBy?: string;
  /** While it is in the tree, everything outside it is behind it, as behind a sheet. The last one in the tree is on top. */
  covers?: boolean;
  /** It shows over the whole window, above whatever covers it, so what a person does to it counts there too. */
  floats?: boolean;
  /** What a person does to it, or to anything in it, counts only while it is just as they saw it, as for a confirm question. A node's own `exact` prop asks for the same. */
  exact?: boolean;
  /** Its `string` and `strings` props that say which of its children go in a place of their own, by id. The rest are its content. */
  slots?: readonly string[];
  /** Which of its slots only show things. Nothing a person can use goes in one. */
  showsOnly?: readonly string[];
  /** Which of its slots hold only a `Screen.Button` each, for a place that can draw nothing else, such as the platform's own menu. */
  buttonsOnly?: readonly string[];
  /** Exactly one of its children is its content; every other is in one of its slots. */
  oneContent?: boolean;
  /** The one part its content is made of, by name, or any of several, for a place that can draw nothing else. */
  contentOnly?: string | readonly string[];
  /** Its `string` props that hold a colour of the app's own, as `#` and six hex digits. `fillColors` says what to draw on it. */
  colors?: readonly string[];
  /** Its other `string` props that a screen reader speaks, such as the name of a button the part draws itself. */
  alsoSpoken?: readonly string[];
}

/** What a tab's symbol can mean. Each platform draws its own for it: standard/hx/icons.md. */
const TAB_ICONS = ["home", "search", "chat", "people", "person", "settings", "list", "calendar", "heart", "bell", "target", "add", "book", "photo", "map", "cart"] as const;

/**
 * What a button's symbol can mean: a tab's, and things a person does. A tree may hold a name that isn't here, and the
 * button is then drawn without a symbol, so an app can use a new name before every kit it ships with has it.
 */
export const BUTTON_ICONS: readonly string[] = Object.freeze([...TAB_ICONS, "tap", "play", "layers", "share", "edit", "delete", "undo", "sign-out", "invite"]);

/** Ouro's own screen parts. One joins when web, Apple and Android all draw it; until then it is a preview. */
export const SCREEN_COMPONENTS: Readonly<Record<string, ScreenPart>> = Object.freeze({
  "Screen.Button": {
    description: "A control a person presses to do one thing, such as Add to list or Send.",
    namedBy: "label",
    props: {
      label: { description: "The words on it, which are also its spoken name.", required: true, type: { kind: "string" } },
      description: { description: "What a press does, when the label doesn't say, such as Send both friends a message right away. It is read after the name and never drawn, so a person who only sees the button doesn't get it: what everybody must know goes in words on the screen. Android reads it after \"Double-tap to\", so words that follow that read well everywhere.", type: { kind: "string" } },
      icon: { description: "What the symbol before its words means, one of BUTTON_ICONS, such as bell. Each platform draws its own for it. A screen reader skips it, because the label says it all. A name the kit doesn't know draws the button without one.", type: { kind: "string" } },
      tone: { description: "The colour role, from the theme.", type: { kind: "enum", values: ["primary", "secondary", "destructive", "success", "warning"], default: "primary" } },
      variant: { description: "Visual weight: solid fills with the tone, soft tints, outline draws the edge, plain draws only the symbol and the words.", type: { kind: "enum", values: ["solid", "soft", "outline", "plain"], default: "solid" } },
      size: { description: "Height. Every size keeps a 44-point target on touch.", type: { kind: "enum", values: ["sm", "md", "lg"], default: "md" } },
      fullWidth: { description: "Fills the width of what it's in, with its symbol and words together in the middle. It does so in a Stack of either direction, whatever Stack says of its other children; in a horizontal one it has a line of its own. Left out, a button is as wide as what it holds, and in a vertical Stack it sits at the start. Either way, words that don't fit wrap. A place that sets its buttons' width or position itself, such as a page's footer, the end of a row or an Empty that centres them, still does.", type: { kind: "boolean", default: false } },
      disabled: { description: "Can't be pressed, and says so to assistive technology.", type: { kind: "boolean", default: false } },
      busy: { description: "What it started is still running: it keeps its width and can't be pressed again.", type: { kind: "boolean", default: false } },
      exact: { description: "A press counts only if the button hasn't changed since the person pressed it, such as Delete 3 photos.", type: { kind: "boolean", default: false } },
    },
    events: { press: { description: "A person pressed it." } },
  },
  "Screen.TextField": {
    description: "A labelled field for a line of text a person types, such as an email address. The kit shows what they type at once and numbers each edit, so typing never waits for a tree and nothing typed is lost.",
    namedBy: "label",
    props: {
      label: { description: "What the field is for, shown above it and its spoken name. A placeholder is never the name.", required: true, type: { kind: "string" } },
      text: { description: "The text in the field. A field that has just appeared takes it. After that, it takes it only when edit is the number of the person's latest edit, and never while a word is half composed, so an answer to older typing never overwrites newer.", type: { kind: "string" } },
      edit: { description: "The number of the edit that text answers, as text, such as 4: the one its last change sent. A field that has just appeared counts on from it, so its next edit is 5. Left out, it is 0, before anything was typed.", type: { kind: "string" } },
      placeholder: { description: "An example of what to type, shown while the field is empty.", type: { kind: "string" } },
      description: { description: "Supporting words under the label, read after the name.", type: { kind: "string" } },
      error: { description: "What is wrong. The field is invalid while it has one, and its edge turns destructive.", type: { kind: "string" } },
      type: { description: "What kind of text it holds; each sets the keyboard and autofill. It never refuses what a person types, so an email field can take a phone number: only error marks it wrong. password adds a show button.", type: { kind: "enum", values: ["text", "email", "password", "tel", "url", "search"], default: "text" } },
      variant: { description: "outline draws the box; plain draws none, for a field in a frame the app draws.", type: { kind: "enum", values: ["outline", "plain"], default: "outline" } },
      size: { description: "md is 44 points tall; lg is 56 with larger text, for a page's main search.", type: { kind: "enum", values: ["md", "lg"], default: "md" } },
      required: { description: "The field must be filled; the label gets a marker and the name says required.", type: { kind: "boolean", default: false } },
      hideLabel: { description: "Hides the label's words; the field keeps it as its name.", type: { kind: "boolean", default: false } },
      clearable: { description: "Adds a Clear button while there is text.", type: { kind: "boolean", default: false } },
      disabled: { description: "The field and its buttons can't be used.", type: { kind: "boolean", default: false } },
    },
    events: {
      change: {
        description: "What the field says now. It is sent after a pause in the typing, when the field leaves the screen, and before the kit tells the app anything else: another event, the system's back, a link, or going to the back. Before those it is sent whenever the newest tree's edit isn't the latest one, even if it was sent before, because an app that started again has lost it. A half-composed word is finished first.",
        value: {
          text: { description: "All of the text in the field.", type: "string" },
          edit: { description: "The number of the person's latest edit, which goes up with each one.", type: "number" },
        },
      },
      submit: { description: "Return or Enter in the field. It sends no words, because a change goes first." },
    },
  },
  "Screen.OtpField": {
    description: "A labelled field for the six-digit code in a text message or an email. Where the platform can offer the code as it arrives, it does. Edits are numbered as Screen.TextField's are.",
    namedBy: "label",
    props: {
      label: { description: "What the code is, such as Six-digit code. It is the field's spoken name.", required: true, type: { kind: "string" } },
      text: { description: "The digits in the field. It takes them when Screen.TextField would take its text, so an app clears a wrong code by sending empty text with the edit that code had.", type: { kind: "string" } },
      edit: { description: "The number of the edit that text answers, as text, as in Screen.TextField.", type: { kind: "string" } },
      description: { description: "Supporting words under the label, read after the name.", type: { kind: "string" } },
      error: { description: "What is wrong, such as That code has expired. The field is invalid while it has one.", type: { kind: "string" } },
      required: { description: "The code must be filled; the label gets a marker and the name says required.", type: { kind: "boolean", default: false } },
      hideLabel: { description: "Hides the label's words; the field keeps it as its name.", type: { kind: "boolean", default: false } },
      disabled: { description: "The code can't be changed.", type: { kind: "boolean", default: false } },
    },
    events: {
      change: {
        description: "What the field says now. It is sent as Screen.TextField's is, and at once when the last digit is in, so an app can check a full code without a button. One sent again has the same edit: check it once.",
        value: {
          text: { description: "The digits in the field, as 0 to 9.", type: "string" },
          edit: { description: "The number of the person's latest edit, which goes up with each one.", type: "number" },
        },
      },
    },
  },
  "Screen.Item": {
    description: "A row in a list: a title, a line under it, and what goes before, after and under the words.",
    namedBy: "title",
    slots: ["media", "actions"],
    showsOnly: ["media"],
    colors: ["fill"],
    props: {
      title: { description: "What the row is, such as a recipe's name.", required: true, type: { kind: "string" } },
      description: { description: "A short line under the title.", type: { kind: "string" } },
      variant: { description: "plain has no frame, for rows in a group; outline is a bordered box for a row on its own.", type: { kind: "enum", values: ["plain", "outline"], default: "plain" } },
      size: { description: "Space above and below the words.", type: { kind: "enum", values: ["md", "sm"], default: "md" } },
      mediaSize: { description: "icon is a muted tile for a symbol or one emoji, hidden from assistive technology; sm, md and lg are pictures.", type: { kind: "enum", values: ["icon", "sm", "md", "lg"], default: "sm" } },
      fill: { description: "A colour of the app's own behind the row, such as #4eac63, the same in light and dark. The kit draws the words black or white, whichever reads better on it.", type: { kind: "string" } },
      pressable: { description: "Pressing the row opens something. Left out, it only shows things, and its actions can still be pressed.", type: { kind: "boolean", default: false } },
      media: { description: "The id of the child that goes before the words. It only shows something.", type: { kind: "string" } },
      actions: { description: "The ids of the children that go after the words, in order.", type: { kind: "strings" } },
      children: { description: "Its media, its actions and its content. The content goes under the words, in this order; where the others are in the list changes nothing.", type: { kind: "children" } },
    },
    events: { press: { description: "A person pressed the row, not a control in it." } },
  },
  "Screen.ItemGroup": {
    description: "A list of rows, with a label over it, lines between them and what to show while there are none.",
    namedBy: "label",
    alsoSpoken: ["loadingLabel"],
    props: {
      label: { description: "The words over the list, which are also its spoken name. A list that shows none has an @label.", type: { kind: "string" } },
      variant: { description: "divided draws a line between rows; plain draws none; outline puts the whole list in one bordered box.", type: { kind: "enum", values: ["divided", "plain", "outline"], default: "divided" } },
      ordered: { description: "The order matters, so assistive technology says each row's place.", type: { kind: "boolean", default: false } },
      empty: { description: "What to show in place of the list and its label when it has no rows, such as No recipes yet. Left out, a list with no rows shows only its label.", type: { kind: "string" } },
      loading: { description: "The first rows are on their way: with none yet, the outlines of a few show in their place, and never the empty words. Once there are rows, it changes nothing.", type: { kind: "boolean", default: false } },
      loadingLabel: { description: "What assistive technology says for the outlines, when Loading isn't right.", type: { kind: "string" } },
      children: { description: "Its rows, in order. Each child is one row: a Screen.Item, or a part that holds one.", type: { kind: "children" } },
    },
  },
  "Screen.Empty": {
    description: "What a page or a list shows when it has nothing in it: what is empty, what to do about it, and the button that does it.",
    namedBy: "title",
    slots: ["media"],
    showsOnly: ["media"],
    contentOnly: "Screen.Button",
    props: {
      title: { description: "What is empty, as a short heading, such as No recipes yet.", required: true, type: { kind: "string" } },
      description: { description: "What the person can do about it, in a sentence.", type: { kind: "string" } },
      variant: { description: "plain sits open on the page; outline draws a dashed edge around it, for a place that something will fill.", type: { kind: "enum", values: ["plain", "outline"], default: "plain" } },
      align: { description: "center is for a page or a panel; start lines it up with the text around it.", type: { kind: "enum", values: ["center", "start"], default: "center" } },
      media: { description: "The id of the child that goes over the title, such as the app's own art. Assistive technology skips it.", type: { kind: "string" } },
      children: { description: "Its media, and the button that does something about it, usually one.", type: { kind: "children" } },
    },
  },
  "Screen.Centered": {
    description: "Part of a page with everything in the middle, such as the picture, the title and the words that open a welcome page. It fills the width. What isn't in it, such as the cards under it, stays as it is.",
    props: {
      gap: { description: "Space between its children, as in a Stack.", type: { kind: "enum", values: ["none", "small", "medium", "large"], default: "medium" } },
      children: { description: "What it holds, from the top down, as in a vertical Stack, except that each child that keeps its own width is in the middle, and so is every line of a Heading or a Text. Only its own children: what is inside one of them, such as the words in a Card or a vertical Stack, stays as it was.", required: true, type: { kind: "children" } },
    },
  },
  "Screen.ConfirmDialog": {
    description: "A question over the screen before something happens, with Cancel and one button that does it. It takes no space where it is in the tree, nor a gap or a line, and stays until a tree leaves it out.",
    namedBy: "title",
    covers: true,
    exact: true,
    alsoSpoken: ["confirmLabel", "cancelLabel"],
    props: {
      title: { description: "The question, such as Delete recipe?", required: true, type: { kind: "string" } },
      description: { description: "A line under it. It is read out when the question opens and again when it changes, so it is also where to say that the action failed.", type: { kind: "string" } },
      confirmLabel: { description: "What the button does, such as Delete, and never OK.", required: true, type: { kind: "string" } },
      cancelLabel: { description: "The other button's words, when Cancel isn't right.", type: { kind: "string" } },
      tone: { description: "The colour role of the button that does it; destructive for what can't be undone.", type: { kind: "enum", values: ["primary", "destructive"], default: "primary" } },
      busy: { description: "What it started is still running: it keeps its width and can't be pressed again. Cancel still works.", type: { kind: "boolean", default: false } },
    },
    events: {
      confirm: { description: "A person said yes. Leave the question out of the next tree, or set busy until it is done." },
      close: { description: "A person said no, with Cancel, Escape or the system's back. It counts even when the question has changed since they saw it." },
    },
  },
  "Screen.Sheet": {
    description: "A panel over the screen for a short task or a choice, such as choosing a cookbook, which a person can drag away. It takes no space where it is in the tree, nor a gap or a line. Leave it out of the tree to close it.",
    namedBy: "title",
    covers: true,
    slots: ["footer"],
    alsoSpoken: ["closeLabel"],
    props: {
      title: { description: "Names the panel for assistive technology and shows at its top.", required: true, type: { kind: "string" } },
      hideTitle: { description: "Hides the title visually; it still names the panel.", type: { kind: "boolean", default: false } },
      description: { description: "A short line under the title, read out when the panel opens.", type: { kind: "string" } },
      closeLabel: { description: "The close button's spoken name, when Close isn't right.", type: { kind: "string" } },
      height: { description: "How much of the window's height it opens to. content fits what it holds, up to the full height; partial opens to about 70% and a drag up takes it to the full height; full opens there. A change to it does nothing while the sheet is open, though a content sheet still grows and shrinks with what it holds.", type: { kind: "enum", values: ["content", "partial", "full"], default: "content" } },
      footer: { description: "The ids of the children in its actions row, in order, the primary one last.", type: { kind: "strings" } },
      children: { description: "Its actions row and its content. The content goes from the top down, laid out as in a vertical Stack, and scrolls when it is taller than the sheet. The title, the close button and the actions row stay in place, except at the accessibility text sizes, where they may scroll too.", type: { kind: "children" } },
    },
    events: {
      close: { description: "A person closed it: dragged it away, or used the close button, Escape, the system's back or a press outside. It has gone from the window, so leave it out of the next tree. It stays closed until this is answered or refused, whatever trees arrive. After that, a tree that still holds it brings it back." },
    },
  },
  "Screen.EmojiPicker": {
    description: "Every emoji the platform has, over the screen, for choosing one. Each platform shows its own picker. It takes no space where it is in the tree, nor a gap or a line. Leave it out of the tree to close it.",
    namedBy: "label",
    covers: true,
    alsoSpoken: ["closeLabel"],
    props: {
      label: { description: "What the emoji is for, such as Add a reaction. It names the picker and is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      closeLabel: { description: "The close button's spoken name, when Close isn't right.", type: { kind: "string" } },
      pictures: { description: "A genmoji or a sticker counts too, on a device that has them. Turn it on only when the app can show one to everybody who will see it, whatever they are on.", type: { kind: "boolean", default: false } },
    },
    events: {
      pick: { description: "A person chose an emoji. The picker has gone, so leave it out of the next tree.", value: { emoji: { description: "The one emoji they chose, as text, in the skin tone they chose it in.", type: "string" } } },
      pickPicture: { description: "A person chose a genmoji or a sticker, which only happens with pictures on. The picker has gone, so leave it out of the next tree.", value: { picture: { description: "What they chose, as a data:image/png;base64, address: 192 by 192 pixels in sRGB, 8 bits a channel, with a clear background, the picture in the middle and scaled to fit.", type: "string" }, description: { description: "What the device says it shows, such as A cat in a hat, or no text when it doesn't say.", type: "string" } } },
      close: { description: "It went with nothing chosen, however that happened. Leave it out of the next tree." },
    },
  },
  "Screen.DrawingPad": {
    description: "Paper to draw on with a finger, a pen or a mouse, with pens in a few colours, undo and done. Give it a Sheet at its full height, as its only child. The kit keeps the lines under its id, so use a new id for blank paper. Not everyone can draw, so offer another way to the same end, such as an emoji.",
    namedBy: "label",
    colors: ["paper"],
    alsoSpoken: ["undoLabel", "doneLabel"],
    props: {
      label: { description: "What the drawing is for, such as Draw a reaction. It names the pad and is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      paper: { description: "A colour of the app's own for the paper, such as #f4e6d0, the same in light and dark. It isn't in the picture. Left out, it is a light grey.", type: { kind: "string" } },
      undoLabel: { description: "The words on the undo button, when Undo isn't right.", type: { kind: "string" } },
      doneLabel: { description: "The words on the button that finishes, when Done isn't right, such as Send.", type: { kind: "string" } },
      busy: { description: "What was drawn is on its way: it stays on the paper and can't be changed or sent again.", type: { kind: "boolean", default: false } },
    },
    events: {
      done: { description: "A person finished their drawing. Set busy while it is on its way, then leave the pad out of the next tree.", value: { picture: { description: "What they drew, as a data:image/png;base64, address: 192 by 192 pixels in sRGB, 8 bits a channel, with a clear background, the drawing in the middle and scaled to fit.", type: "string" } } },
    },
  },
  "Screen.Toast": {
    description: "A short message over the app that says what just happened, is read out once and goes by itself, with one button at most, such as Undo. It goes in the page itself and takes no space there. In a later tree it does nothing unless it has changed, and then it shows again. Leaving it out takes it away, so when a tab's page is left out, move a live one to the page that is showing.",
    namedBy: "message",
    floats: true,
    exact: true,
    alsoSpoken: ["actionLabel", "closeLabel"],
    props: {
      message: { description: "What happened, in a few words, such as Recipe saved.", required: true, type: { kind: "string" } },
      description: { description: "A second line under the message.", type: { kind: "string" } },
      tone: { description: "The colour role of its icon; secondary has none. A destructive one interrupts a screen reader.", type: { kind: "enum", values: ["primary", "secondary", "destructive", "success", "warning"], default: "secondary" } },
      actionLabel: { description: "The words on its one button, a short verb, such as Undo. With one, it stays until a person dismisses it.", type: { kind: "string" } },
      closeLabel: { description: "The spoken name of the button that dismisses it, when Dismiss isn't right.", type: { kind: "string" } },
    },
    events: {
      action: { description: "A person pressed its button. It has gone, so leave it out of the next tree." },
      close: { description: "It went: a person dismissed it, or its time ran out. Leave it out of the next tree." },
    },
  },
  "Screen.SwipeActions": {
    description: "A row with actions that a swipe shows. The same ones are always in a menu too, so a swipe is never the only way.",
    namedBy: "label",
    slots: ["leading", "trailing"],
    buttonsOnly: ["leading", "trailing"],
    oneContent: true,
    alsoSpoken: ["actionsLabel"],
    props: {
      label: { description: "What the row is, such as a message's subject. It names the row and the button that opens the menu, and is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      actionsLabel: { description: "The name of the button that opens the menu, when Actions for and the label isn't right.", type: { kind: "string" } },
      leading: { description: "The ids of the buttons a swipe toward the end shows, in order. A long swipe presses the first, or does nothing while that one is disabled or busy.", type: { kind: "strings" } },
      trailing: { description: "The ids of the buttons a swipe toward the start shows, in order. A long swipe presses the first, or does nothing while that one is disabled or busy.", type: { kind: "strings" } },
      children: { description: "One row, usually a Screen.Item, and the buttons. The menu lists the leading ones first. Of a button, the swipe and the menu use everything but variant, size, icon and fullWidth, and one with no tone is primary, as anywhere. With no buttons there is no menu and nothing to swipe.", type: { kind: "children" } },
    },
  },
  "Screen.Picture": {
    description: "A small picture from the app's own files, such as a sticker or a drawing somebody sent, with an emoji in its place until it is there. It fits the place that holds it, such as a row's media, and anywhere else it is as big as an emoji in the text. For a picture at a web address, use Image.",
    namedBy: "label",
    colors: ["paper"],
    props: {
      label: { description: "What it shows, in words, such as A drawing from Sam. It is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      file: { description: "The path the app saved the picture under with its file-write job. It is a small PNG, JPEG or WebP, 1024 pixels a side at most. A new picture needs a new path, because a kit keeps the one it has read.", required: true, type: { kind: "string" } },
      emoji: { description: "The one emoji that shows until the file is there, and whenever the picture can't be shown.", required: true, type: { kind: "string" } },
      paper: { description: "A colour of the app's own behind the picture, such as #f4e6d0, the same in light and dark. Give it to a drawing, whose ink could be the same colour as what is behind. Left out, there is none.", type: { kind: "string" } },
    },
  },
  "Screen.Reaction": {
    description: "One reaction in a Screen.ReactionRing: an emoji or a small picture a person presses to send it, or presses again to take it back.",
    namedBy: "label",
    colors: ["paper"],
    props: {
      label: { description: "What it is, in words, such as Raised hands. It is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      emoji: { description: "The one emoji on it. With a picture, it shows until the picture is there, and whenever it can't be shown.", required: true, type: { kind: "string" } },
      picture: { description: "A picture to show instead of the emoji, by the path it was saved under, as in Screen.Picture's file.", type: { kind: "string" } },
      paper: { description: "A colour of the app's own behind the picture, as Screen.Picture's paper is.", type: { kind: "string" } },
      mine: { description: "The person has reacted this way, so a press takes it back.", type: { kind: "boolean", default: false } },
      disabled: { description: "Can't be pressed, and says so to assistive technology.", type: { kind: "boolean", default: false } },
    },
    events: { press: { description: "A person pressed it. The ring shuts by itself." } },
  },
  "Screen.ReactionRing": {
    description: "A round button that opens a ring of reactions over the page. It opens and shuts by itself, and the app hears only what a person chose.",
    namedBy: "label",
    slots: ["centre"],
    showsOnly: ["centre"],
    contentOnly: "Screen.Reaction",
    alsoSpoken: ["closeLabel"],
    props: {
      label: { description: "What the button does, such as React. It names the button and the open ring, and is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      closeLabel: { description: "The close button's name, when Close isn't right.", type: { kind: "string" } },
      open: { description: "Whether it is open when it first shows. After that a person opens and shuts it, and a new tree doesn't.", type: { kind: "boolean", default: false } },
      disabled: { description: "Can't be opened, and says so to assistive technology. An open ring shuts. A reaction pressed just before still counts, unless it is disabled too.", type: { kind: "boolean", default: false } },
      centre: { description: "The id of the child in the middle of the open ring, such as the app's own art. Assistive technology skips it.", type: { kind: "string" } },
      children: { description: "The reactions, clockwise from the top, and what is in the middle.", type: { kind: "children" } },
    },
  },
  "Screen.ReactedBy": {
    description: "Who reacted one way to something: the emoji or a small picture, with their names beside it. It is only shown and can't be pressed; Screen.ReactionRing is for reacting. Put several in a horizontal Stack, which wraps.",
    namedBy: "label",
    colors: ["paper"],
    props: {
      label: { description: "What it says, in words, with the names in the order they show, such as Raised hands from Sam and Priya. It is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      emoji: { description: "The one emoji they reacted with. With a picture, it shows until the picture is there, and whenever it can't be shown.", required: true, type: { kind: "string" } },
      names: { description: "Who reacted, as it shows, such as Sam, Priya.", required: true, type: { kind: "string" } },
      picture: { description: "A picture to show instead of the emoji, by the path it was saved under, as in Screen.Picture's file.", type: { kind: "string" } },
      paper: { description: "A colour of the app's own behind the picture, as Screen.Picture's paper is.", type: { kind: "string" } },
      mine: { description: "The person is one of them, so it stands out. Say so in the label and the names too.", type: { kind: "boolean", default: false } },
    },
  },
  "Screen.Page": {
    description: "A whole screen: a bar with its title, under it what it holds, which scrolls and can be refreshed, and a footer that stays at the bottom. It is the root of its tree, a tab's page, or one of a Screen.TwoPages.",
    namedBy: "title",
    slots: ["footer"],
    colors: ["fill"],
    alsoSpoken: ["refreshLabel", "refreshingLabel", "moreLabel", "loadingMoreLabel"],
    props: {
      title: { description: "The page's name, in the bar.", required: true, type: { kind: "string" } },
      hideTitle: { description: "The page has no bar, such as a step of an app's first run; the title still names it for assistive technology. What it holds may have one level 1 Heading. A page that is refreshable, or has a fill, has its bar.", type: { kind: "boolean", default: false } },
      fill: { description: "A colour of the app's own for the bar, such as #6b3f1d, the same in light and dark. The kit draws what is on it black or white, whichever reads better.", type: { kind: "string" } },
      layout: { description: "inset puts margins around the children and a gap between them; edge has neither, for rows that run from side to side.", type: { kind: "enum", values: ["inset", "edge"], default: "inset" } },
      refreshable: { description: "A person can ask for what's new, by pulling the page down or with the platform's other ways.", type: { kind: "boolean", default: false } },
      refreshing: { description: "What's new is on its way, whoever asked. The page can still be used, and can't be refreshed again.", type: { kind: "boolean", default: false } },
      refreshLabel: { description: "The name of the button or action that refreshes, when Refresh isn't right.", type: { kind: "string" } },
      refreshingLabel: { description: "What assistive technology says while it refreshes, when Refreshing isn't right.", type: { kind: "string" } },
      more: { description: "Whether there is more to add after what it holds. near asks when a person comes near the end, press waits for them to press the button there, as after one that failed, and loading says it is on its way.", type: { kind: "enum", values: ["none", "near", "press", "loading"], default: "none" } },
      moreLabel: { description: "The words on the button at the end, when Show more isn't right.", type: { kind: "string" } },
      loadingMoreLabel: { description: "What assistive technology says while more is on its way, when Loading more isn't right.", type: { kind: "string" } },
      show: { description: "The id of something in it to bring into view and point out, such as what a notification was about. Leave it out again after shown.", type: { kind: "string" } },
      fadesIn: { description: "It fades in over the page before when it becomes the root in place of one with another id, such as an app's tabs after its first run. Left out, the change is as the platform does it. Only for the root.", type: { kind: "boolean", default: false } },
      footer: { description: "The ids of the children that stay at the bottom while the rest scrolls, from the top down, such as the page's main button and a short line. Each is a Screen.Button or a Text. They sit at the bottom when everything fits too, so nothing above moves them. When they would leave too little room for the rest, as very large text or the keyboard can, they come after it and scroll with it.", type: { kind: "strings" } },
      children: { description: "Its footer, and what it holds, from the top down, laid out as in a vertical Stack. A Heading in it is level 2 or 3, because the title is level 1, unless hideTitle is on.", type: { kind: "children" } },
    },
    events: {
      refresh: { description: "A person asked for what's new." },
      more: { description: "A person came near the end, or pressed the button there. Add what comes next, or say with more that there is none." },
      shown: { description: "The kit is done with what show names: it is in view and marked, or the person scrolled elsewhere first.", value: { part: { description: "The id it was given in show.", type: "string" } } },
    },
  },
  "Screen.TabView": {
    description: "An app's main pages, one at a time, with the platform's own tabs to go between them. It is the root of its tree.",
    namedBy: "label",
    contentOnly: "Screen.Tab",
    alsoSpoken: ["loadingLabel"],
    props: {
      label: { description: "What the tabs are for, such as Main. It is only spoken, so it needs no @label.", required: true, type: { kind: "string" } },
      current: { description: "The id of the tab that is showing.", required: true, type: { kind: "string" } },
      loadingLabel: { description: "What assistive technology says while an empty page waits for the app, when Loading isn't right.", type: { kind: "string" } },
      fadesIn: { description: "It fades in over the page before when it becomes the root in place of one with another id, such as an app's tabs after its first run. Left out, the change is as the platform does it. Only for the root.", type: { kind: "boolean", default: false } },
      children: { description: "Its two to five tabs, in order.", type: { kind: "children" } },
    },
    events: { select: { description: "A person chose another tab. The kit has shown it already.", value: { tab: { description: "The id of the tab they chose.", type: "string", names: "children" } } } },
  },
  "Screen.Tab": {
    description: "One of an app's main pages in a Screen.TabView: a symbol over a short word, and the page it shows.",
    namedBy: "label",
    contentOnly: ["Screen.Page", "Screen.TwoPages"],
    props: {
      label: { description: "The word under the symbol, which is also its spoken name. One short word, such as Feed.", required: true, type: { kind: "string" } },
      icon: { description: "What the symbol means. Each platform draws its own for it.", type: { kind: "enum", values: TAB_ICONS, default: "list" } },
      children: { description: "Its page, or a Screen.TwoPages. Only the current tab needs one: leave it out of the others to send less.", type: { kind: "children" } },
    },
  },
  "Screen.TwoPages": {
    description: "Two pages, side by side or above and below a fold where there is room for both, and the main one alone where there isn't. The device decides, and the app isn't told. It is the root of its tree, or what a tab shows.",
    contentOnly: "Screen.Page",
    props: {
      main: { description: "The id of the page that shows when there is room for one. A screen reader and the keyboard reach it first.", required: true, type: { kind: "string" } },
      top: { description: "The id of the page that goes above a fold, when it isn't the first. Name the page a person is writing on, so the keyboard covers the other one.", type: { kind: "string" } },
      fadesIn: { description: "It fades in over the page before when it becomes the root in place of one with another id, such as an app's tabs after its first run. Left out, the change is as the platform does it. Only for the root.", type: { kind: "boolean", default: false } },
      children: { description: "Its two pages. The first is at the start of a wide window, and on top when top is left out.", type: { kind: "children" } },
    },
  },
});

/** Why an app's own screen parts can't join its screens, or an empty list when they can. */
export function screenPartProblems(parts: unknown): string[] {
  if (!isObj(parts)) return ["parts is an object of { name: spec }."];
  const problems: string[] = [];
  for (const [name, spec] of Object.entries(parts)) {
    const at = `component ${name}`;
    if (!/^App\.[A-Z][A-Za-z0-9]*$/.test(name)) problems.push(`${at}: a screen part of your own is named App. and then a capital letter, letters and digits, such as App.Wheel.`);
    // The same rules an app's own card components follow, for everything but the name.
    problems.push(...localComponentProblems({ AppPart: spec }).map((p) => p.replace("component AppPart", at)));
    if (!isObj(spec) || !isObj(spec.props)) continue;
    // A misspelt `covers` or `exact` would switch a safeguard off without a word.
    const unknown = (o: Record<string, unknown>, known: string[], where: string): void => {
      for (const k of Object.keys(o)) if (!known.includes(k)) problems.push(`${where} has no ${k}; it holds ${known.join(", ")}.`);
    };
    unknown(spec, ["description", "props", "events", "namedBy", "covers", "exact", "slots", "showsOnly", "buttonsOnly", "oneContent", "contentOnly", "colors", "alsoSpoken"], at);
    for (const key of ["disabled", "exact"]) {
      const prop = own(spec.props, key);
      const type = isObj(prop) && isObj(prop.type) ? prop.type : undefined;
      if (prop !== undefined && !(type?.kind === "boolean" && type.default === false)) problems.push(`${at}: prop ${key} is a boolean that is false when left out, because an event's check reads it.`);
    }
    const props = spec.props;
    const kindOf = (key: unknown): unknown => {
      const prop = typeof key === "string" ? own(props, key) : undefined;
      return isObj(prop) && isObj(prop.type) ? prop.type.kind : undefined;
    };
    for (const flag of ["covers", "exact", "oneContent"]) if (spec[flag] !== undefined && typeof spec[flag] !== "boolean") problems.push(`${at}: ${flag} is true or false.`);
    if (spec.namedBy !== undefined && kindOf(spec.namedBy) !== "string") problems.push(`${at}: namedBy is one of its string props.`);
    if (spec.namedBy === undefined && spec.covers === true) problems.push(`${at}: it covers the screen, so namedBy says which prop a screen reader speaks.`);
    if (spec.slots !== undefined && !(Array.isArray(spec.slots) && spec.slots.every((s) => ["string", "strings"].includes(kindOf(s) as string)) && new Set(spec.slots).size === spec.slots.length && kindOf("children") === "children")) problems.push(`${at}: slots lists its string and strings props that name its children, each once, and it has a children prop.`);
    if (Array.isArray(spec.slots) && spec.namedBy !== undefined && spec.slots.includes(spec.namedBy)) problems.push(`${at}: ${spec.namedBy} can't be both a slot and namedBy, or a screen reader would speak a child's id.`);
    for (const kind of ["showsOnly", "buttonsOnly"]) {
      const some = spec[kind];
      if (some !== undefined && !(Array.isArray(some) && Array.isArray(spec.slots) && some.every((s) => (spec.slots as unknown[]).includes(s)))) problems.push(`${at}: ${kind} lists some of its slots.`);
    }
    if (Array.isArray(spec.showsOnly) && Array.isArray(spec.buttonsOnly) && spec.showsOnly.some((s) => (spec.buttonsOnly as unknown[]).includes(s))) problems.push(`${at}: a slot is in showsOnly or buttonsOnly, not both.`);
    if (spec.oneContent === true && !Array.isArray(spec.slots)) problems.push(`${at}: oneContent is for a part with slots.`);
    if (spec.contentOnly !== undefined) {
      const only = spec.contentOnly;
      const names: unknown[] = Array.isArray(only) ? only : [only];
      const known = names.length > 0 && names.every((name) => typeof name === "string" && (own(SCREEN_COMPONENTS, name) ?? own(parts, name)) !== undefined);
      if (!known || kindOf("children") !== "children") problems.push(`${at}: contentOnly is the name of a screen part, or a list of them, core's or the app's own, such as Screen.Button, and it has a children prop.`);
    }
    if (spec.colors !== undefined && !(Array.isArray(spec.colors) && spec.colors.every((s) => kindOf(s) === "string" && s !== spec.namedBy && !(Array.isArray(spec.slots) && spec.slots.includes(s))))) problems.push(`${at}: colors lists string props that are neither namedBy nor a slot.`);
    if (spec.alsoSpoken !== undefined && !(Array.isArray(spec.alsoSpoken) && spec.alsoSpoken.every((s) => kindOf(s) === "string" && s !== spec.namedBy && !(Array.isArray(spec.slots) && spec.slots.includes(s))))) problems.push(`${at}: alsoSpoken lists string props that are neither namedBy nor a slot.`);
    if (spec.events === undefined) continue;
    if (!isObj(spec.events)) {
      problems.push(`${at}: events is an object of { name: { description, value? } }.`);
      continue;
    }
    if (spec.namedBy === undefined && spec.covers !== true && Object.keys(spec.events).length) problems.push(`${at}: a person can use it, so namedBy says which prop a screen reader speaks.`);
    for (const [event, e] of Object.entries(spec.events)) {
      const there = `${at}: event ${event}`;
      if (isObj(e)) unknown(e, ["description", "value"], there);
      if (!/^[a-z][a-zA-Z]*$/.test(event) || event in Object.prototype) problems.push(`${there} starts with a lower-case letter, holds letters, and isn't a built-in such as constructor or toString.`);
      if (!isObj(e) || typeof e.description !== "string" || !e.description) problems.push(`${there} is { description, value? }.`);
      else if (e.value !== undefined && (!isObj(e.value) || !Object.keys(e.value).length)) problems.push(`${there}'s value is an object of { field: { description, type } }; leave it out when it sends nothing.`);
      else for (const [key, f] of Object.entries(e.value ?? {})) {
        const field = `${there}'s ${key}`;
        if (isObj(f)) unknown(f, ["description", "type", "names", "all"], field);
        if (!/^[a-z][a-zA-Z]*$/.test(key) || key in Object.prototype) problems.push(`${field} starts with a lower-case letter, holds letters, and isn't a built-in such as constructor or toString.`);
        if (event === "change" && key === "edit" && isObj(f) && f.type !== "number") problems.push(`${field} is a number: a change with an edit is what a person typed.`);
        if (!isObj(f) || typeof f.description !== "string" || !f.description || !["string", "strings", "boolean", "number"].includes(f.type as string)) problems.push(`${field} is { description, type }, and its type is string, strings, boolean or number.`);
        else {
          if (f.names !== undefined && !((f.type === "string" || f.type === "strings") && kindOf(f.names) === (f.names === "children" ? "children" : "strings"))) problems.push(`${field} names children or one of its strings props, and is text or a list of text.`);
          if (f.all !== undefined && (typeof f.all !== "boolean" || (f.all && (f.type !== "strings" || f.names === undefined)))) problems.push(`${field} can say all only for a list of text with names.`);
        }
      }
    }
  }
  return problems;
}

/** What a renderer needs to draw an app's own screens. It isn't a `Catalog`, so nothing that takes an agent's catalog takes it. */
export interface ScreenCatalog {
  screen: typeof SCREEN_VERSION;
  components: Readonly<Record<string, ScreenPart>>;
}

/**
 * HX's components that only show things, Ouro's screen parts, and the app's own `parts`. TextField, Checkbox and Select
 * write to a card's data, which a screen doesn't have. It throws, naming every problem, when a part is wrong.
 */
export function screenCatalog(parts: Readonly<Record<string, ScreenPart>> = {}): ScreenCatalog {
  const problems = screenPartProblems(parts);
  if (problems.length) throw new Error(problems.join(" "));
  const shown = Object.entries(COMPONENTS).filter(([name]) => !INPUT_COMPONENTS.includes(name));
  return { screen: SCREEN_VERSION, components: Object.freeze({ ...Object.fromEntries(shown), ...SCREEN_COMPONENTS, ...parts }) };
}

// ---------------------------------------------------------------------------------------------------------------
// The tree
// ---------------------------------------------------------------------------------------------------------------

/** The id of the first node from here down that has events, or undefined. */
function firstUsable(catalog: ScreenCatalog, node: unknown): string | undefined {
  if (!isNode(node)) return undefined;
  if (Object.keys(own(catalog.components, node.component)?.events ?? {}).length) return node.id;
  for (const c of node.children) {
    const found = firstUsable(catalog, c);
    if (found !== undefined) return found;
  }
  return undefined;
}

/** Whether the node with this id is here and always drawn: outside what shows over the page, a swipe's buttons and what a ring opens. */
function scrollsWith(catalog: ScreenCatalog, node: unknown, id: string): boolean {
  if (!isNode(node)) return false;
  const part = own(catalog.components, node.component);
  if (part?.covers || part?.floats) return false;
  if (node.id === id) return true;
  if (node.component === "Screen.ReactionRing") return false;
  const hidden = (part?.buttonsOnly ?? []).flatMap((slot) => own(node.props, slot));
  return node.children.some((c) => isNode(c) && !hidden.includes(c.id) && scrollsWith(catalog, c, id));
}

/**
 * Every problem in a screen's tree: what `validateTree` finds, an id used twice, and a part without a well-formed name.
 * An empty list means it renders.
 */
export function screenTreeProblems(catalog: ScreenCatalog, tree: unknown): TreeProblem[] {
  // A screen has no actions: a press goes to the app's own code as an event.
  const problems = validateTree({ catalogId: "screen", components: catalog.components, actions: {} }, tree);
  // validateTree has said so; the walk below would exhaust the stack.
  if (tooNestedAt(tree) !== undefined) return problems;
  const seen = new Set<string>();
  /** The level 1 heading of each page that hides its title, by the page's place. */
  const headed = new Set<string>();
  // `bare` is the place of the page n is in, if that hides its title, or null inside something that covers such a page.
  const visit = (n: unknown, at: string, parent?: string, bare?: string | null): void => {
    // validateTree has said what is wrong with one that isn't a node.
    if (!isObj(n) || typeof n.id !== "string" || typeof n.component !== "string" || !isObj(n.props) || !Array.isArray(n.children)) return;
    if (seen.has(n.id)) problems.push({ path: `${at}/id`, message: `${JSON.stringify(n.id)} is another node's id. Fix: give each its own, and never one that meant something else.` });
    seen.add(n.id);
    const part = own(catalog.components, n.component);
    // It fills the window and scrolls, so inside anything else it would have no height.
    if (n.component === "Screen.Page" && at !== "" && parent !== "Screen.Tab" && parent !== "Screen.TwoPages") problems.push({ path: `${at}/component`, message: "Screen.Page is a whole screen, so it holds the others. Fix: make it the root, a tab's page, or one of a Screen.TwoPages." });
    if (n.component === "Screen.TwoPages" && at !== "" && parent !== "Screen.Tab") problems.push({ path: `${at}/component`, message: "Screen.TwoPages fills the window, so it holds the others. Fix: make it the root, or what a tab shows." });
    if (n.component === "Screen.TabView" && at !== "") problems.push({ path: `${at}/component`, message: "Screen.TabView is an app's whole window, so it holds the others. Fix: make it the root." });
    if (n.component === "Screen.Tab" && parent !== "Screen.TabView") problems.push({ path: `${at}/component`, message: "Screen.Tab is one tab of a Screen.TabView. Fix: put it in one." });
    // It floats over the window, so inside another part it would read as that part's: a row of a list, or part of a question.
    if (n.component === "Screen.Toast" && parent !== "Screen.Page") problems.push({ path: `${at}/component`, message: "Screen.Toast shows over the whole window. Fix: put it in the Screen.Page itself, beside what the page holds." });
    // A tab's page comes as the platform's tabs do it, and one of two pages comes with the other.
    if (at !== "" && ["Screen.Page", "Screen.TwoPages"].includes(n.component) && n.props.fadesIn === true) problems.push({ path: `${at}/props/fadesIn`, message: "fadesIn is for a screen's root, which takes the place of the page before. Fix: set it on the root, or leave it out." });
    const show = n.component === "Screen.Page" ? own(n.props, "show") : undefined;
    if (typeof show === "string" && !n.children.some((c) => scrollsWith(catalog, c, show))) problems.push({ path: `${at}/props/show`, message: `show names ${JSON.stringify(show)}, which isn't something this page always shows. Fix: name something in it, outside any sheet, question, toast, swipe or ring, or leave it out.` });
    if (n.component === "Screen.TabView") problems.push(...tabProblems(n.children, n.props.current, at));
    if (n.component === "Screen.TwoPages") problems.push(...twoPagesProblems(n.children, n.props, at));
    if (n.component === "Screen.Tab" && n.children.length > 1) problems.push({ path: `${at}/children`, message: `Screen.Tab shows one page, and this has ${n.children.length}. Fix: give it one, or put two in a Screen.TwoPages.` });
    if (n.component === "Screen.Page") {
      bare = n.props.hideTitle === true ? at : undefined;
      // The bar holds the refresh button, which is the only way to refresh without touch on some platforms.
      if (bare !== undefined) for (const [key, why] of [["refreshable", "the refresh button is in the bar"], ["fill", "fill colours the bar"]] as const) {
        if (own(n.props, key) !== undefined && n.props[key] !== false) problems.push({ path: `${at}/props/${key}`, message: `hideTitle leaves out the bar, and ${why}. Fix: leave out one of them.` });
      }
      const footer = own(n.props, "footer");
      if (Array.isArray(footer)) for (const c of n.children) {
        if (isObj(c) && footer.includes(c.id) && c.component !== "Screen.Button" && c.component !== "Text") problems.push({ path: `${at}/props/footer`, message: `footer holds buttons and short lines, and ${JSON.stringify(c.id)} is a ${c.component}. Fix: make it a Screen.Button or a Text, or leave it out here.` });
      }
    }
    if (bare !== undefined && part?.covers) bare = null;
    if (n.component === "Heading" && n.props.level === 1 && isObj(tree) && ["Screen.Page", "Screen.TabView", "Screen.TwoPages"].includes(tree.component as string)) {
      if (bare === null) problems.push({ path: `${at}/props/level`, message: "What covers the page has a title of its own. Fix: use level 2 or 3." });
      else if (bare === undefined) problems.push({ path: `${at}/props/level`, message: "The page's title is its one level 1 heading. Fix: use level 2 or 3." });
      else if (headed.has(bare)) problems.push({ path: `${at}/props/level`, message: "The page has a level 1 heading already. Fix: use level 2 or 3." });
      else headed.add(bare);
    }
    if (part?.namedBy !== undefined) {
      const words = own(n.props, part.namedBy);
      const label = own(n.props, "@label");
      if (typeof label === "string") {
        // validateTree has checked the label itself. What it can't know is which words this part shows.
        const fault = n.component.startsWith("Screen.") && typeof words === "string" && nameFault(label) === undefined ? nameFault(label, words) : undefined;
        if (fault) problems.push({ path: `${at}/props/@label`, message: `@label ${fault}` });
      } else if (typeof words === "string") {
        const fault = nameFault(words);
        if (fault) problems.push({ path: `${at}/props/${part.namedBy}`, message: `${part.namedBy} ${fault}` });
      } else if (words === undefined && !part.props[part.namedBy]!.required) problems.push({ path: `${at}/props/${part.namedBy}`, message: `${n.component} needs ${part.namedBy} or an @label: a screen reader speaks it.` });
    }
    for (const key of part?.alsoSpoken ?? []) {
      const words = own(n.props, key);
      const fault = typeof words === "string" ? nameFault(words) : undefined;
      if (fault) problems.push({ path: `${at}/props/${key}`, message: `${key} ${fault}` });
    }
    const edit = own(n.props, "edit");
    if (isTyping(part, "change") && typeof edit === "string" && !EDIT.test(edit)) problems.push({ path: `${at}/props/edit`, message: `edit is ${JSON.stringify(edit)}, which isn't the number of an edit. Fix: send back the one its last change had, in digits such as 4, or leave it out.` });
    const code = own(n.props, "text");
    if (n.component === "Screen.OtpField" && typeof code === "string" && !CODE.test(code)) problems.push({ path: `${at}/props/text`, message: `text is ${JSON.stringify(code)}, which isn't a code. Fix: up to six digits, 0 to 9, or empty to clear it.` });
    for (const key of part?.colors ?? []) {
      const color = own(n.props, key);
      if (typeof color === "string" && !HEX.test(color)) problems.push({ path: `${at}/props/${key}`, message: `${key} is ${JSON.stringify(color)}, which isn't a colour. Fix: # and six hex digits, such as #4eac63.` });
    }
    // A child is in one place: a slot that names it, or the part's content.
    const placed = new Set<unknown>();
    const ids = n.children.map((c) => (isObj(c) ? c.id : undefined));
    for (const slot of part?.slots ?? []) {
      const given = own(n.props, slot);
      for (const id of Array.isArray(given) ? given : [given]) {
        // validateTree has said so when it isn't text.
        if (typeof id !== "string") continue;
        if (!ids.includes(id)) problems.push({ path: `${at}/props/${slot}`, message: `${slot} names ${JSON.stringify(id)}, which isn't one of its children. Fix: put it in children, or leave it out here.` });
        else if (placed.has(id)) problems.push({ path: `${at}/props/${slot}`, message: `${slot} names ${JSON.stringify(id)}, which already has a place. Fix: name each child once.` });
        placed.add(id);
        const child = n.children.find((c) => isObj(c) && c.id === id);
        const used = part!.showsOnly?.includes(slot) ? firstUsable(catalog, child) : undefined;
        if (used !== undefined) problems.push({ path: `${at}/props/${slot}`, message: `${slot} only shows things, and ${JSON.stringify(used)} is something a person uses. Fix: put it in another place.` });
        if (part!.buttonsOnly?.includes(slot) && isObj(child) && child.component !== "Screen.Button") problems.push({ path: `${at}/props/${slot}`, message: `${slot} holds only buttons, and ${JSON.stringify(id)} isn't a Screen.Button. Fix: make it one, or put it in another place.` });
      }
    }
    if (part?.oneContent) {
      const rest = ids.filter((id) => !placed.has(id)).length;
      if (rest !== 1) problems.push({ path: `${at}/children`, message: `${n.component} holds one child besides those ${part.slots!.join(" and ")} name, and this has ${rest}. Fix: give it one, and name each of the others in its place.` });
    }
    const only = part?.contentOnly === undefined ? [] : [part.contentOnly].flat();
    if (only.length) for (const [i, c] of n.children.entries()) {
      if (isObj(c) && typeof c.id === "string" && !placed.has(c.id) && !only.includes(c.component as string)) problems.push({ path: `${at}/children/${i}`, message: `${n.component} is made of ${only.join(" or ")}, and ${JSON.stringify(c.id)} isn't one. Fix: make it one${part!.slots?.length ? `, or name it in ${part!.slots.join(" or ")}` : ""}.` });
    }
    // An event names one of these, so each is there once, as a child's id is.
    for (const e of Object.values(part?.events ?? {})) for (const f of Object.values(e.value ?? {})) {
      const list = f.names === undefined || f.names === "children" ? undefined : own(n.props, f.names);
      if (Array.isArray(list) && new Set(list).size !== list.length && !problems.some((p) => p.path === `${at}/props/${f.names}`)) problems.push({ path: `${at}/props/${f.names}`, message: `${f.names} holds the same id twice. Fix: give each its own.` });
    }
    n.children.forEach((c, i) => visit(c, `${at}/children/${i}`, n.component as string, bare));
  };
  visit(tree, "");
  return problems;
}

function tabProblems(tabs: readonly unknown[], current: unknown, at: string): TreeProblem[] {
  const problems: TreeProblem[] = [];
  if (tabs.length < 2 || tabs.length > 5) problems.push({ path: `${at}/children`, message: `Screen.TabView holds two to five tabs, and this has ${tabs.length}. Fix: ${tabs.length < 2 ? "add one, or make the page the root" : "put the others in a page"}.` });
  if (typeof current !== "string") return problems;
  const i = tabs.findIndex((t) => isObj(t) && t.id === current);
  const tab = tabs[i];
  if (!isObj(tab)) problems.push({ path: `${at}/props/current`, message: `current names ${JSON.stringify(current)}, which isn't one of its tabs. Fix: name one of them.` });
  else if (tab.component === "Screen.Tab" && Array.isArray(tab.children) && tab.children.length === 0) problems.push({ path: `${at}/children/${i}/children`, message: `${JSON.stringify(current)} is the tab that is showing, and it has no page. Fix: give it one.` });
  return problems;
}

function twoPagesProblems(pages: readonly unknown[], props: Record<string, unknown>, at: string): TreeProblem[] {
  const problems: TreeProblem[] = [];
  if (pages.length !== 2) problems.push({ path: `${at}/children`, message: `Screen.TwoPages holds two pages, and this has ${pages.length}. Fix: ${pages.length < 2 ? "add one, or use a Screen.Page on its own" : "leave out the others"}.` });
  for (const key of ["main", "top"]) {
    const id = own(props, key);
    if (typeof id === "string" && !pages.some((p) => isObj(p) && p.id === id)) problems.push({ path: `${at}/props/${key}`, message: `${key} names ${JSON.stringify(id)}, which isn't one of its pages. Fix: name one of them.` });
  }
  return problems;
}

// ---------------------------------------------------------------------------------------------------------------
// Two pages
// ---------------------------------------------------------------------------------------------------------------

/** What a Screen.TwoPages has to fill, in points, with no on-screen keyboard up: a keyboard never changes which pages show. */
export interface PagesRoom {
  width: number;
  height: number;
  /**
   * In a tab, how wide a column the tabs take at the start of a window this size, when they have one there. Give the
   * whole window as the room. The column shows when every place starts beside it; otherwise a page is on each side of a
   * fold, and the tabs go in one of those pages. Deciding both at once keeps one from moving the other back and forth.
   */
  tabs?: number;
  /** The fold, when it crosses the room. */
  fold?: {
    /** upright runs up and down, like a book's spine; across runs from side to side, like a laptop's hinge. */
    runs: "upright" | "across";
    /** Where it begins and ends: from the start side for an upright one, which is the right in a right-to-left language, and from the top for one across. The same number twice when it has no width. */
    from: number;
    to: number;
    /** Half folded, as the platform says it, rather than lying flat. */
    bent: boolean;
  };
}

/** Where a page goes, in points from the room's top and its start side. */
export interface PagePlace {
  page: string;
  start: number;
  top: number;
  width: number;
  height: number;
}

/** The narrowest or shortest either of two pages may be. */
const LEAST_PAGE = 260;
/** Nothing is drawn this near the middle of a fold, on either side. */
const FOLD_MARGIN = 24;
/** Two pages fit side by side from here with no upright fold: the width is the one a TabView's tabs move at, and the height leaves out a phone on its side. */
const WIDE = 768;
const TALL = 480;
/** A flat fold across something narrower is a phone's, which lies open all day. */
const FLAT_FOLD_WIDE = 600;

/** The pages of a Screen.TwoPages that show, and where, in the order a person reads them: the main one first. */
export function twoPagesLayout(pages: { first: string; second: string; main: string; top?: string }, room: PagesRoom): PagePlace[] {
  const { width, height, tabs = 0 } = room;
  const places = ((): PagePlace[] => {
    const one = [{ page: pages.main, start: tabs, top: 0, width: width - tabs, height }];
    const upright = room.fold?.runs === "upright";
    const length = upright ? width : height;
    const fold = room.fold && room.fold.from > 0 && room.fold.to < length ? room.fold : undefined;
    if (fold && (upright || fold.bent || width < WIDE)) {
      const middle = (fold.from + fold.to) / 2;
      const before = Math.min(fold.from, middle - FOLD_MARGIN);
      const after = Math.max(fold.to, middle + FOLD_MARGIN);
      if (before < LEAST_PAGE || length - after < LEAST_PAGE) return one;
      if (upright) return [{ page: pages.first, start: 0, top: 0, width: before, height }, { page: pages.second, start: after, top: 0, width: width - after, height }];
      if (!fold.bent && width < FLAT_FOLD_WIDE) return one;
      const upper = pages.top ?? pages.first;
      return [{ page: upper, start: 0, top: 0, width, height: before }, { page: upper === pages.first ? pages.second : pages.first, start: 0, top: after, width, height: height - after }];
    }
    if (width < WIDE || height < TALL) return one;
    const half = (width - tabs) / 2;
    if (half < LEAST_PAGE) return one;
    return [{ page: pages.first, start: tabs, top: 0, width: half, height }, { page: pages.second, start: tabs + half, top: 0, width: half, height }];
  })();
  return places[0]!.page === pages.main ? places : places.reverse();
}

// ---------------------------------------------------------------------------------------------------------------
// A page's footer
// ---------------------------------------------------------------------------------------------------------------

/** What a Screen.Page with a footer has to fill, and how tall its parts are at the person's text size, in points. */
export interface FooterRoom {
  /** The page's own height; in a tab, down to the tabs. */
  height: number;
  /** How much of that the on-screen keyboard covers, from the bottom; 0 when it is away, or floats. */
  keyboard: number;
  /** What the page keeps clear at its top: the bar with the space behind the clock, or that space alone without a bar. */
  top: number;
  /** All it holds but the footer, with its margins and the button for more. */
  content: number;
  /** The footer with its margins, and with the space the home bar needs while the keyboard is away. */
  footer: number;
}

export interface FooterPlace {
  /** The footer stays where it is while the rest scrolls. Otherwise it comes after the rest and scrolls with it. */
  stays: boolean;
  /** Where the footer's top is, from the page's top, before anything is scrolled. */
  from: number;
  /** How far the page scrolls: enough for the last thing to come clear of the footer, and no more. */
  scrolls: number;
}

/**
 * Where a page's footer goes. It stays while at least half of the height the keyboard leaves is free for the rest. The page
 * scrolls equally far either way, so a keyboard that comes or goes never changes how far down somebody can be.
 */
export function pageFooterPlace(room: FooterRoom): FooterPlace {
  const { top, content, footer } = room;
  const height = room.height - room.keyboard;
  const stays = 2 * (height - top - footer) >= height;
  const bottom = height - footer;
  return { stays, from: stays ? bottom : Math.max(bottom, top + content), scrolls: Math.max(0, top + content - bottom) };
}

// ---------------------------------------------------------------------------------------------------------------
// From one page to the next
// ---------------------------------------------------------------------------------------------------------------

/** The roots that are drawn, by id. Each is a whole screen: a page, an app's tabs or two pages. */
export interface ScreenPages {
  /**
   * From the back to the front. During a fade `current` goes to full and each one in front of it goes to clear, both from
   * where they are now, and each one behind it stays as it is. The one at the back is always full.
   */
  pages: readonly string[];
  /** The only one a person can use, and the only one a screen reader or the keyboard finds. */
  current: string;
}

/**
 * The pages to draw once `root` is the newest tree. `showing` is what was drawn until now, left out for an app's first
 * tree. Call it again with the same root when a person turns reduced motion on. Once every page has got to where it was
 * going, the fade is over and only `current` is drawn.
 */
export function screenPages(showing: ScreenPages | undefined, root: ComposedNode, reducedMotion = false): ScreenPages {
  const current = root.id;
  const alone = { pages: [current], current };
  if (!showing || reducedMotion) return alone;
  if (current === showing.current) return showing;
  if (root.props.fadesIn !== true) return alone;
  return { pages: showing.pages.includes(current) ? showing.pages : [...showing.pages, current], current };
}

// ---------------------------------------------------------------------------------------------------------------
// A colour of the app's own
// ---------------------------------------------------------------------------------------------------------------

const HEX = /^#[0-9a-f]{6}$/i;

/** What to draw on a colour of the app's own, each as `#rrggbb` in lower case. */
export interface FillColors {
  /** The colour itself; with more contrast, a shade of it when the words need one. */
  fill: string;
  /** Black or white. */
  words: "#000000" | "#ffffff";
  hover: string;
  pressed: string;
}

/**
 * The words on `fill` and its shades under a pointer and held down. Black or white is always at least 4.58 to 1 on any
 * colour, and the words keep 4.5 on every shade, or 7 with `moreContrast`, for a person who asked their device for it.
 * The contrast is in 64-bit floats and everything else in whole numbers, so a port that does the same gives the same bytes; with 32-bit ones some shades go the other way. It throws when `fill` isn't `#rrggbb`.
 */
export function fillColors(fill: string, moreContrast = false): FillColors {
  if (!HEX.test(fill)) throw new Error(`${JSON.stringify(fill)} isn't # and six hex digits, such as #4eac63.`);
  const given = [1, 3, 5].map((i) => parseInt(fill.slice(i, i + 2), 16));
  const light = (rgb: readonly number[]): number => {
    const [r, g, b] = rgb.map((c) => (c / 255 <= 0.04045 ? c / 255 / 12.92 : ((c / 255 + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!;
  };
  const white = 1.05 / (light(given) + 0.05) >= (light(given) + 0.05) / 0.05;
  const contrast = (rgb: readonly number[]): number => (white ? 1.05 / (light(rgb) + 0.05) : (light(rgb) + 0.05) / 0.05);
  // `percent` of the way to `end`, rounded half up.
  const toward = (rgb: readonly number[], end: number, percent: number): number[] => rgb.map((c) => Math.floor((c * (100 - percent) + end * percent + 50) / 100));
  const [wordsEnd, farEnd] = white ? [255, 0] : [0, 255];
  const least = moreContrast ? 7 : 4.5;
  let base = given;
  for (let percent = 1; contrast(base) < least; percent++) base = toward(given, farEnd, percent);
  // Toward the words, which shows on black and white too, unless they would stop being readable.
  const end = contrast(toward(base, wordsEnd, 16)) >= least ? wordsEnd : farEnd;
  const hex = (rgb: readonly number[]): string => `#${rgb.map((c) => c.toString(16).padStart(2, "0")).join("")}`;
  return { fill: hex(base), words: white ? "#ffffff" : "#000000", hover: hex(toward(base, end, 8)), pressed: hex(toward(base, end, 16)) };
}

// ---------------------------------------------------------------------------------------------------------------
// The events
// ---------------------------------------------------------------------------------------------------------------

/** What a kit tells the app a person did. */
export interface ScreenEventMessage {
  /** The node's id. */
  id: string;
  event: string;
  value?: Readonly<Record<string, string | readonly string[] | boolean | number>>;
  /** How it arrived, for the app's record only. A program can send any of them, so it proves nothing. */
  origin?: PressOrigin;
}

/** A node's children that are nodes, so a tree nobody checked can't throw. */
const nodesIn = (n: ComposedNode): ComposedNode[] => n.children.filter(isNode);
const isNode = (n: unknown): n is ComposedNode => isObj(n) && typeof n.id === "string" && typeof n.component === "string" && isObj(n.props) && Array.isArray(n.children);

/** The nodes from the root to the one with this id, itself last; empty when it isn't there. */
function pathTo(node: ComposedNode, id: string): ComposedNode[] {
  if (node.id === id) return [node];
  for (const c of nodesIn(node)) {
    const rest = pathTo(c, id);
    if (rest.length) return [node, ...rest];
  }
  return [];
}

/** The covering part on top: the last one in the tree, as the last drawn is above the rest. One in a tab that isn't showing covers nothing. */
function topCover(catalog: ScreenCatalog, node: ComposedNode): ComposedNode | undefined {
  for (const c of nodesIn(node).reverse()) {
    if (node.component === "Screen.TabView" && c.id !== node.props.current) continue;
    const found = topCover(catalog, c);
    if (found) return found;
  }
  return own(catalog.components, node.component)?.covers ? node : undefined;
}

/** Whether two JSON values are the same, whatever order their keys are in. */
function same(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (Array.isArray(a) && Array.isArray(b)) return a.length === b.length && a.every((v, i) => same(v, b[i]));
  if (!isObj(a) || !isObj(b)) return false;
  const keys = Object.keys(a);
  return keys.length === Object.keys(b).length && keys.every((k) => Object.hasOwn(b, k) && same(a[k], b[k]));
}

/** The number of an edit, as a tree holds it. Fifteen digits, which every platform's numbers hold exactly. */
const EDIT = /^(0|[1-9][0-9]{0,14})$/;

/** What a code field holds: some of its six digits, or none. */
const CODE = /^[0-9]{0,6}$/;

/** Whether an event is what a person typed: a `change` that sends the number of its edit. */
const isTyping = (part: ScreenPart | undefined, event: string): boolean => event === "change" && own(own(part?.events ?? {}, event)?.value ?? {}, "edit") !== undefined;

/**
 * Whether two nodes are the same to the person who acted. In a field they type in, `text` may differ when `edit` does
 * too: that is the app answering what they typed just before they pressed.
 */
function sameToThem(catalog: ScreenCatalog, a: ComposedNode, b: ComposedNode): boolean {
  if (a.id !== b.id || a.component !== b.component || a.children.length !== b.children.length) return false;
  const typed = isTyping(own(catalog.components, a.component), "change") && !same(a.props.edit, b.props.edit);
  const props = (n: ComposedNode) => (typed ? { ...n.props, text: null, edit: null } : n.props);
  const others = nodesIn(b);
  return same(props(a), props(b)) && nodesIn(a).every((c, i) => others[i] !== undefined && sameToThem(catalog, c, others[i]));
}

/** Why a field's value is wrong for this node, or undefined. */
function fieldFault(field: ScreenEventField, node: ComposedNode, v: unknown): string | undefined {
  const texts = field.type === "string" ? [v] : v;
  if (field.type === "boolean") return typeof v === "boolean" ? undefined : "is true or false.";
  if (field.type === "number") return typeof v === "number" && Number.isFinite(v) ? undefined : "is a finite number.";
  if (!Array.isArray(texts) || !texts.every((t) => typeof t === "string")) return field.type === "string" ? "is text." : "is a list of text.";
  if (field.names === undefined) return undefined;
  const given = field.names === "children" ? nodesIn(node).map((c) => c.id) : own(node.props, field.names);
  const now = Array.isArray(given) ? given : [];
  const gone = texts.find((t) => !now.includes(t));
  if (gone !== undefined) return `names ${JSON.stringify(gone)}, which isn't there now.`;
  if (field.all && (texts.length !== now.length || new Set(texts).size !== texts.length)) return "holds each one that is there now, once.";
  return undefined;
}

/**
 * Why an event doesn't count, or an empty list when it does. `tree` is the newest one that passed `screenTreeProblems`,
 * read when the event's turn comes, after the app answered the one before. `drawn` is the tree that was on the screen
 * when the person acted, just as the app sent it; often it's the same one. On a page a kit kept for a tab whose page the
 * app has left out since, it's the last tree that held that page. A
 * sheet the kit had closed by then, because the person put it away, is left out of it: they no longer saw it.
 *
 * What is `exact` holds everything inside it: a button in a question counts only while the whole question is as it was.
 * Closing a `Screen.ConfirmDialog` counts even then, because saying no is always safe.
 *
 * What a person typed (a `change` that sends its `edit`) counts in a field that is disabled, covered or changed by now,
 * because they typed it before. For the last one from a field that has gone, pass the last tree that held it as both.
 */
export function screenEventProblems(catalog: ScreenCatalog, tree: ComposedNode, event: unknown, drawn: ComposedNode): TreeProblem[] {
  const no = (path: string, message: string): TreeProblem[] => [{ path, message }];
  for (const t of [tree, drawn]) if (!isNode(t) || tooNestedAt(t) !== undefined) return no("", "The newest screen and the one the person acted on are both trees that passed their check.");
  if (!isObj(event) || typeof event.id !== "string" || typeof event.event !== "string") return no("", "An event is { id, event, value?, origin? }.");
  const extra = Object.keys(event).find((k) => !["id", "event", "value", "origin"].includes(k));
  if (extra !== undefined) return no(`/${extra}`, `An event has no ${extra}.`);
  if (event.origin !== undefined && !(PRESS_ORIGINS as readonly unknown[]).includes(event.origin)) return no("/origin", `origin is one of ${PRESS_ORIGINS.join(", ")}.`);
  const path = pathTo(tree, event.id);
  const node = path.at(-1);
  if (!node) return no("/id", `${JSON.stringify(event.id)} is no longer on the screen.`);
  const part = own(catalog.components, node.component);
  const declared = own(part?.events ?? {}, event.event);
  if (!declared) return no("/event", `${node.component} has no event ${JSON.stringify(event.event)}.`);
  const fields = declared.value ?? {};

  if (!isTyping(part, event.event)) {
    if (node.props.disabled === true) return no("/id", `${JSON.stringify(event.id)} is disabled.`);
    if (node.component === "Screen.Button" && node.props.busy === true) return no("/id", `${JSON.stringify(event.id)} is busy.`);
    if (node.component === "Screen.ConfirmDialog" && event.event === "confirm" && node.props.busy === true) return no("/id", `${JSON.stringify(event.id)} is busy.`);
    if (node.component === "Screen.DrawingPad" && event.event === "done" && node.props.busy === true) return no("/id", `${JSON.stringify(event.id)} is busy.`);
    if (node.component === "Screen.Toast" && event.event === "action" && node.props.actionLabel === undefined) return no("/id", `${JSON.stringify(event.id)} has no button.`);
    if (node.component === "Screen.EmojiPicker" && event.event === "pickPicture" && node.props.pictures !== true) return no("/id", `${JSON.stringify(event.id)} doesn't take pictures.`);
    if (node.component === "Screen.Item" && node.props.pressable !== true) return no("/id", `${JSON.stringify(event.id)} isn't pressable.`);
    if (node.component === "Screen.Page" && event.event === "refresh" && node.props.refreshable !== true) return no("/id", `${JSON.stringify(event.id)} isn't refreshable.`);
    if (node.component === "Screen.Page" && event.event === "refresh" && node.props.refreshing === true) return no("/id", `${JSON.stringify(event.id)} is refreshing.`);
    if (node.component === "Screen.Page" && event.event === "more" && node.props.more === "loading") return no("/id", `${JSON.stringify(event.id)} is loading more.`);
    if (node.component === "Screen.Page" && event.event === "more" && node.props.more !== "near" && node.props.more !== "press") return no("/id", `${JSON.stringify(event.id)} has no more to load.`);
    const cover = topCover(catalog, tree);
    // Tabs that were free when the person chose one stay chosen, though a sheet has opened on the page they left.
    const wasFree = node.component === "Screen.TabView" && topCover(catalog, drawn) === undefined;
    // The kit reports it; nobody pressed anything. Refused, the app would keep asking for what the person has seen.
    const reports = node.component === "Screen.Page" && event.event === "shown";
    if (cover && !path.includes(cover) && !wasFree && !part!.floats && !reports) return no("/id", `${JSON.stringify(event.id)} is behind ${JSON.stringify(cover.id)}.`);
    const isExact = (n: ComposedNode): boolean => own(catalog.components, n.component)?.exact === true || n.props.exact === true;
    const before = pathTo(drawn, event.id);
    if (before.at(-1)?.component !== node.component) return no("/id", `${JSON.stringify(event.id)} wasn't on the screen the person acted on.`);
    // The outermost one, in either tree: it holds any other.
    const now = path.find(isExact);
    const then = before.find(isExact);
    // Saying no is safe whatever the question has become, and a no that did nothing would leave the person stuck in it.
    const saidNo = node.component === "Screen.ConfirmDialog" && event.event === "close";
    if (!saidNo && (now || then) && !(now && then && sameToThem(catalog, now, then))) return no("/id", `${JSON.stringify((now ?? then)!.id)} changed after the person acted.`);
  }

  const value = event.value === undefined ? {} : event.value;
  if (!isObj(value)) return no("/value", "value is an object of the event's fields.");
  const stray = Object.keys(value).find((k) => own(fields, k) === undefined);
  if (stray !== undefined) return no(`/value/${stray}`, `${event.event} has no ${stray}.`);
  for (const [key, field] of Object.entries(fields)) {
    const fault = fieldFault(field, node, own(value, key));
    if (fault) return no(`/value/${key}`, `${key} ${fault}`);
  }
  // A late one must not put away what the app has asked for since.
  if (node.component === "Screen.Page" && event.event === "shown" && value.part !== node.props.show) return no("/value/part", `part names ${JSON.stringify(value.part)}, which isn't what show names now.`);
  if (isTyping(part, event.event) && !EDIT.test(String(value.edit))) return no("/value/edit", "edit is a whole number from 0, of up to 15 digits.");
  if (node.component === "Screen.OtpField" && !CODE.test(value.text as string)) return no("/value/text", "text is up to six digits, 0 to 9.");
  return [];
}
