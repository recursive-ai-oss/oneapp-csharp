# The kit

`RecursiveAI.OneApp.Kit` (namespace `OneApp.Kit`) is a set of markup components whose look follows shadcn/ui's published design: the same sizes, radii, spacing,
states and colour tokens. It depends only on `RecursiveAI.OneUI`, so it runs natively and in the browser.

Every component is a normal OneUI component: a template, a stylesheet and a class. Parameters are typed; callbacks are `Action` or `Action<T>` parameters.

## Using it

Wrap the page in a `Theme`. It declares the tokens, paints the background and sets the base text style.

```html
<Theme Dark="{Dark}">
  <Card>
    <CardHeader><CardTitle>Sign in</CardTitle><CardDescription>Use your work address.</CardDescription></CardHeader>
    <CardContent>
      <Label For="mail">Email</Label>
      <Input Id="mail" Type="email" Value="{Email}" OnValueChange="{v => Email = v}" />
    </CardContent>
    <CardFooter><Button OnClick="{Submit}">Continue</Button></CardFooter>
  </Card>
</Theme>
```

A project that uses the kit references `OneApp.Kit`; the markup compiler reads its components from the referenced assembly.

## Tokens

Taken from the theming page of ui.shadcn.com, <https://ui.shadcn.com/docs/theming> ("Default Theme CSS", neutral base colour), on 2026-11-29. The names and values are the
published ones; `--radius-sm` to `--radius-4xl` are the scale the page derives from `--radius`. `Theme.css` declares them on `.theme` (light) and `.theme.dark`.
`--font-sans` and `--font-mono` are the kit's own: Geist first, then the platform's UI font (`ui-sans-serif`, `system-ui`), then the packaged Liberation Sans. The kit does not ship font files, so Geist is used only where it is installed or the app bundles it; see [fonts.md](fonts.md) for how installed fonts are found and how characters the stack lacks (CJK, Arabic, Indic, Thai, emoji) fall back to them.

An app themes by overriding tokens on an element inside the `Theme`; custom properties inherit:

```css
.my-app { --primary: oklch(0.55 0.2 260); --primary-foreground: oklch(0.985 0 0); --radius: 0.5rem; }
```

| Token | Light | Dark |
|---|---|---|
| `--radius` | `0.625rem` | `(same)` |
| `--background` | `oklch(1 0 0)` | `oklch(0.145 0 0)` |
| `--foreground` | `oklch(0.145 0 0)` | `oklch(0.985 0 0)` |
| `--card` | `oklch(1 0 0)` | `oklch(0.205 0 0)` |
| `--card-foreground` | `oklch(0.145 0 0)` | `oklch(0.985 0 0)` |
| `--popover` | `oklch(1 0 0)` | `oklch(0.205 0 0)` |
| `--popover-foreground` | `oklch(0.145 0 0)` | `oklch(0.985 0 0)` |
| `--primary` | `oklch(0.205 0 0)` | `oklch(0.922 0 0)` |
| `--primary-foreground` | `oklch(0.985 0 0)` | `oklch(0.205 0 0)` |
| `--secondary` | `oklch(0.97 0 0)` | `oklch(0.269 0 0)` |
| `--secondary-foreground` | `oklch(0.205 0 0)` | `oklch(0.985 0 0)` |
| `--muted` | `oklch(0.97 0 0)` | `oklch(0.269 0 0)` |
| `--muted-foreground` | `oklch(0.556 0 0)` | `oklch(0.708 0 0)` |
| `--accent` | `oklch(0.97 0 0)` | `oklch(0.269 0 0)` |
| `--accent-foreground` | `oklch(0.205 0 0)` | `oklch(0.985 0 0)` |
| `--destructive` | `oklch(0.577 0.245 27.325)` | `oklch(0.704 0.191 22.216)` |
| `--border` | `oklch(0.922 0 0)` | `oklch(1 0 0 / 10%)` |
| `--input` | `oklch(0.922 0 0)` | `oklch(1 0 0 / 15%)` |
| `--ring` | `oklch(0.708 0 0)` | `oklch(0.556 0 0)` |
| `--chart-1` | `oklch(0.646 0.222 41.116)` | `oklch(0.488 0.243 264.376)` |
| `--chart-2` | `oklch(0.6 0.118 184.704)` | `oklch(0.696 0.17 162.48)` |
| `--chart-3` | `oklch(0.398 0.07 227.392)` | `oklch(0.769 0.188 70.08)` |
| `--chart-4` | `oklch(0.828 0.189 84.429)` | `oklch(0.627 0.265 303.9)` |
| `--chart-5` | `oklch(0.769 0.188 70.08)` | `oklch(0.645 0.246 16.439)` |
| `--sidebar` | `oklch(0.985 0 0)` | `oklch(0.205 0 0)` |
| `--sidebar-foreground` | `oklch(0.145 0 0)` | `oklch(0.985 0 0)` |
| `--sidebar-primary` | `oklch(0.205 0 0)` | `oklch(0.488 0.243 264.376)` |
| `--sidebar-primary-foreground` | `oklch(0.985 0 0)` | `oklch(0.985 0 0)` |
| `--sidebar-accent` | `oklch(0.97 0 0)` | `oklch(0.269 0 0)` |
| `--sidebar-accent-foreground` | `oklch(0.205 0 0)` | `oklch(0.985 0 0)` |
| `--sidebar-border` | `oklch(0.922 0 0)` | `oklch(1 0 0 / 10%)` |
| `--sidebar-ring` | `oklch(0.708 0 0)` | `oklch(0.556 0 0)` |
| `--code-comment` | `oklch(0.5 0.0 0)` | `oklch(0.72 0.0 0)` |
| `--code-keyword` | `oklch(0.5 0.2 310)` | `oklch(0.78 0.13 310)` |
| `--code-string` | `oklch(0.47 0.12 150)` | `oklch(0.8 0.13 150)` |
| `--code-number` | `oklch(0.5 0.13 50)` | `oklch(0.8 0.12 60)` |
| `--code-constant` | `oklch(0.5 0.165 255)` | `oklch(0.78 0.11 255)` |
| `--code-type` | `oklch(0.5 0.085 200)` | `oklch(0.8 0.1 200)` |
| `--code-function` | `oklch(0.5 0.17 275)` | `oklch(0.78 0.11 275)` |
| `--code-property` | `oklch(0.47 0.1 235)` | `oklch(0.8 0.1 235)` |
| `--code-tag` | `oklch(0.5 0.19 20)` | `oklch(0.77 0.135 20)` |
| `--code-attribute` | `oklch(0.5 0.105 75)` | `oklch(0.8 0.1 80)` |
| `--code-variable` | `oklch(0.5 0.17 350)` | `oklch(0.78 0.13 350)` |
| `--code-meta` | `oklch(0.5 0.03 250)` | `oklch(0.75 0.03 250)` |
| `--code-heading` | `oklch(0.45 0.17 260)` | `oklch(0.8 0.1 260)` |
| `--code-added` | `oklch(0.47 0.13 150)` | `oklch(0.8 0.14 150)` |
| `--code-removed` | `oklch(0.5 0.2 25)` | `oklch(0.77 0.135 25)` |

The `--code-*` tokens are the kit's own, not shadcn/ui's (it has none): the colours of `CodeBlock`'s syntax runs, each at least 4.5:1 against `--muted` in both themes (the lowest are 5.3:1 light and 6.1:1 dark; a test checks every one). Override them like any token.

The live ui.shadcn.com site shows pure black for light `--foreground`, `--card-foreground`, `--popover-foreground` and `--primary` (its own site theme), where the page above publishes
`oklch(0.145 0 0)` and `oklch(0.205 0 0)`. The kit follows the published values.

## Class, style and native attributes

Every kit component passes what a caller writes on its tag beyond its parameters to the element a shadcn/ui user expects `className` and props to reach: the `button` of `Button`, `Checkbox`,
`Switch` and `TabsTrigger`; the `input` of `Input`; the `textarea` of `Textarea`; the `select` trigger button of `SelectBox`; the root of `Card`, `Badge`, `Avatar`, `Separator`, `Label`,
`Tabs`, `TabsList`, `TabsContent`, `ScrollArea`, `Theme`, the card, dialog, select-group and menu parts, and the table parts (`Table` reaches the `table` itself); the content panel of
`Dialog`, `Popover` and `DropdownMenu`; the wrapper of `Tooltip`, `DatePicker`, `Calendar`, `DataTable`, `VirtualList`, `Toaster` and `UpdateBanner`. `class` is added to the component's own
classes, `style` wins over the component's own style of the same property, and `id`, `data-*`, `aria-*`, every attribute the element takes (`maxlength`, `min`, `max`, `step`, `rows`,
`autofocus`, `autocomplete`, `pattern`, `name`, `required`, `spellcheck`) and any `on:` event (`on:keydown`, `on:input`, `on:focus`) go there too, beside the component's own handlers:

```html
<Button class="grow" style="width: 220px" data-role="primary" on:keydown="{Keys++}">Save</Button>
<Input maxlength="8" autocomplete="name" autofocus bind:value="Name" on:keydown="{Entered(e)}" />
<Textarea rows="3" maxlength="120" />
```

A parameter of the component (`Id`, `AriaLabel`, `Disabled`) is still set through the parameter. `AlertDialog`, `Sheet`, `Drawer` and `CommandDialog` have no element of their own to forward to (each wraps a `Dialog`): set the
attributes on a `Dialog` when you need them. See `samples/Styled`.

## Components

All members are for the UI thread. Form controls take `Id`, so a `Label` with `For` activates them, and `Disabled`, which dims the control to 50 %, blocks its events and takes it out of
the Tab order. Focus is a 3 px ring of `--ring` at 50 % (`:focus-visible`). An invalid control gets the destructive border and a 20 % ring (40 % in dark).

| Component | Parameters | Notes |
|---|---|---|
| `Theme` | `Dark` | Root of a themed subtree; the page behind it takes the background and `color-scheme` too, so a short page fills the window. |
| `Button` | `Variant` (`Default`, `Secondary`, `Destructive`, `Outline`, `Ghost`, `Link`), `Size` (`Default`, `Xs`, `Sm`, `Lg`, `Icon`, `IconXs`, `IconSm`, `IconLg`), `Disabled`, `Type`, `Id`, `AriaLabel`, `OnClick` | The content is the label. An icon size needs `AriaLabel`. |
| `Input` | `Value`, `Type` (`text`, `email`, `password`, `search`, `url`, `tel`, `number`, `date`, `time`, `datetime-local`, `month`, `week`, `file`), `Placeholder`, `Id`, `Name`, `AriaLabel`, `Disabled`, `ReadOnly`, `Required`, `Invalid`, `OnValueChange` | Two-way: pass `Value` and `OnValueChange`. |
| `Textarea` | as `Input`, without `Type` | At least 64 px high. |
| `NativeSelect` | `Value`, `Id`, `Name`, `AriaLabel`, `Disabled`, `Required`, `Invalid`, `OnValueChange`; `<option>` and `<optgroup>` inside | The system's `<select>` in the kit's look (32 px, rounded border, chevron). Two-way: pass `Value` and `OnValueChange`. Attributes go to the `select`. |
| `Label` | `For` | A `label` element. |
| `Checkbox` | `Checked`, `Disabled`, `Invalid`, `Id`, `AriaLabel`, `OnCheckedChange` | A `button` with `role="checkbox"`; click and Space request the opposite value. With `OnCheckedChange` set it is controlled (shows only `Checked`, so a parent can refuse); without one it keeps its own state. |
| `Switch` | `Checked`, `Disabled`, `Size` (`Default`, `Sm`), `Id`, `AriaLabel`, `OnCheckedChange` | A `button` with `role="switch"`; controlled like `Checkbox`. |
| `Card`, `CardHeader`, `CardTitle`, `CardDescription`, `CardAction`, `CardContent`, `CardFooter` | `Card.Size` (`Default`, `Sm`), `CardFooter.Vertical` | The footer runs to the card's edge. |
| `Badge` | `Variant` (`Default`, `Secondary`, `Destructive`, `Outline`, `Ghost`, `Link`) | |
| `Separator` | `Orientation`, `Decorative` | `role="separator"` with `aria-orientation`, or `role="none"` when decorative. |
| `Avatar` | `Src`, `Alt`, `Fallback`, `Size` (`Default`, `Sm`, `Lg`) | The initials sit behind the picture and stay if it fails to load. |
| `Tabs`, `TabsList`, `TabsTrigger`, `TabsContent` | every part takes `Model` (a `TabsModel`); `TabsTrigger` and `TabsContent` take `Value`; `TabsTrigger` takes `Disabled` and `Line`; `TabsList` takes `Variant` (`Default`, `Line`) | The app owns the `TabsModel`, may set `Model.Value`, and hears changes on `ValueChanged`. |

Keyboard follows the WAI-ARIA Authoring Practices. Buttons, checkboxes and switches are `button` elements, so Enter and Space activate them the way the engine activates any button.
Tabs: the selected trigger has `tabindex="0"` and `aria-selected="true"`, the others `tabindex="-1"`. Left and Right (Up and Down for a vertical model) move to the next or previous
enabled tab and wrap; Home and End go to the first and last; the selection follows the key. Panels are `role="tabpanel"` and exist only for the selected tab.

## Controls and feedback

Radio groups, sliders, progress, alerts, skeletons, spinners, accordions, collapsibles, breadcrumbs, pagination, toggles and toggle groups. Like the components above they take
the tokens from the nearest `Theme`. Every one of them marks the element a person expects (the root, or the button) to receive what the tag carries beyond its parameters:
`class`, `style`, `id`, `data-*`, `aria-*`, the element's own attributes and `on:` events, so `<Toggle aria-label="Bold" class="tool">B</Toggle>` and
`<Skeleton style="width: 250px; height: 16px" />` need no wrapper. Parts that share state take a model, as `Tabs` does; the model's `Value` or `Values` is what the app reads and
sets, and its `ValueChanged` or `Changed` event tells the app what the person did. `samples/KitGallery/ControlsGallery` shows each in each state; `samples/KitControls` opens it in a window.

| Component | Parameters | Notes |
|---|---|---|
| `RadioGroup`, `RadioGroupItem`, `RadioGroupModel` | `RadioGroup`: `Model`, `AriaLabel`, `Orientation` (`Vertical` by default); `RadioGroupItem`: `Model`, `Value`, `Disabled`, `Invalid`, `Id`, `AriaLabel`; model: `Value`, `Disabled`, `ValueChanged` | `role="radiogroup"` and `role="radio"` with `aria-checked`. One radio is in the Tab order (the chosen one, else the first enabled); Up, Left, Down and Right move the choice and focus and wrap over disabled radios. |
| `Slider` | `Value`, `Min` (0), `Max` (100), `Step` (1), `Disabled`, `AriaLabel`, `Id`, `OnValueChange` | One thumb, horizontal. `role="slider"` with `aria-valuemin`, `aria-valuemax` and `aria-valuenow`. Click or drag the track; arrow keys step, Page Up and Page Down take ten steps, Home and End go to the ends. Controlled when `OnValueChange` is set, like `Switch`. |
| `Progress` | `Value` (`double?`, null is indeterminate), `Max` (100), `AriaLabel` | `role="progressbar"`; an indeterminate bar has no `aria-valuenow` and fades in and out. |
| `Alert`, `AlertTitle`, `AlertDescription` | `Alert`: `Variant` (`Default`, `Destructive`), `HasIcon` | `role="alert"`. The icon goes in the `icon` slot, a 16 px `<svg>` drawn with `currentColor`. |
| `Skeleton` | none | A pulsing box; size it with `style` or `class` on the tag. Hidden from assistive technology. |
| `Spinner` | `Label` ("Loading") | `role="status"`, 16 px, current text colour; resize with `style` on the tag. |
| `Accordion`, `AccordionItem`, `AccordionModel` | `AccordionItem`: `Model`, `Value`, `Title`, `Disabled`, and a `title` slot for a richer header; `new AccordionModel(multiple, params openValues)`, `Collapsible` | The header is a `button` in an `h3` with `aria-expanded` and `aria-controls`; the content is a `role="region"` labelled by it, in the document only while open. Down, Up, Home and End move between enabled headers. A model that is not `multiple` keeps one item open. |
| `Collapsible`, `CollapsibleTrigger`, `CollapsibleContent`, `CollapsibleModel` | every part takes `Model`; model: `Open`, `Disabled`, `OpenChanged` | The WAI-ARIA disclosure pattern. The trigger is an unstyled `button` (give it a look with `class` or put an icon in it). |
| `Breadcrumb`, `BreadcrumbItem`, `BreadcrumbLink`, `BreadcrumbPage`, `BreadcrumbSeparator`, `BreadcrumbEllipsis` | `Breadcrumb.AriaLabel` ("breadcrumb"), `BreadcrumbLink.Href`, `BreadcrumbEllipsis.Label` ("More") | A `nav` holding an `ol`; write the separators between the items. The page is `aria-current="page"`. |
| `PaginationBar`, `PaginationModel` | `PaginationBar`: `Model`, `AriaLabel`; model: `new PaginationModel(pageCount, page)`, `Page`, `PageCount`, `Siblings`, `Next()`, `Previous()`, `PageChanged` | Previous, page numbers with ellipses, Next. The number of entries stays the same wherever the current page is. |
| `Pagination`, `PaginationContent`, `PaginationItem`, `PaginationLink`, `PaginationEllipsis` | `PaginationLink`: `Active`, `Disabled`, `Kind` (`Page`, `Previous`, `Next`), `Label` | The parts for a custom pager. The current page has `aria-current="page"`. |
| `Toggle` | `Pressed`, `Disabled`, `Variant` (`Default`, `Outline`), `Size` (`Default`, `Sm`, `Lg`), `OnPressedChange` | A button with `aria-pressed`; controlled when `OnPressedChange` is set. Label an icon-only toggle with `aria-label` on the tag. |
| `ToggleGroup`, `ToggleGroupItem`, `ToggleGroupModel` | `ToggleGroupItem`: `Model`, `Value`, `Disabled`; `new ToggleGroupModel(multiple, params onValues)` with `Variant`, `Size`, `Spacing` (units of 4 px; 0 joins the items), `Orientation` | `role="group"` with `aria-pressed` items. One item is in the Tab order and the arrow keys move focus (WAI-ARIA toolbar pattern); they do not change what is on. |

### Syntax colours

`CodeTokenizer` (`OneApp.Kit`) is public, for apps that colour code in their own markup: `CodeTokenizer.Tokenize(text, language)` returns runs (`CodeToken`: start, length, `CodeTokenKind`) in order, covering every character but the line breaks and never spanning one; `TokenizeLine(language, line, state, tokens)` scans one line and returns the state the next starts in, so an editor or a stream rescans only from the first changed line. `CodeLanguages.Parse(name)` maps a name or extension to a `CodeLanguage`. Any thread; nothing is cached.

| Language | Coloured |
|---|---|
| C# | keywords, primitive types, `true`/`false`/`null`, strings (regular, verbatim, interpolated, raw, multi-line), chars, numbers with radix and suffix, `//` and `/* */` comments, preprocessor lines, types and calls by shape |
| JavaScript, TypeScript | keywords (TypeScript adds the type-level ones), strings, template literals with `${}` holes (nested), regular expression literals (told from division by what comes before), numbers, comments, object keys, calls and types by shape |
| JSON | keys, strings, numbers, `true`/`false`/`null`, comments |
| HTML, XML | tags, attributes, values (also across lines), comments, declarations, entities; `script` and `style` content as JavaScript and CSS |
| CSS | at-rules, selectors (element, class, id, pseudo), properties, custom properties, values, numbers with units, colours, `!important`, functions, comments |
| Bash | keywords, command names, options, `NAME=` assignments, variables inside and outside double quotes, single and double quoted strings across lines, comments, a leading `$ ` prompt |
| Python | keywords, strings with prefixes and triple quotes, numbers, decorators, `def`/`class` names, constants, builtin types, comments |
| YAML | keys, plain and quoted scalars, numbers and constants, block scalars, anchors, aliases, tags, flow collections, comments, document markers |
| SQL | keywords and types in any case, functions, strings (`''` escapes, multi-line), quoted identifiers, parameters, numbers, comments |
| Markdown | headings, list, quote and rule markers, code spans, fenced blocks (their content is plain), links |
| Diff | file and hunk headers, added and removed lines, "no newline" notes |

Limits: the scanners read one line at a time with a little carried state, so they are approximations of each grammar, not parsers. Not handled: C# interpolation holes holding strings (the whole interpolated string is one string), shell here-documents, YAML multi-line quoted scalars, JSX text, Markdown emphasis and HTML inline, and fenced code inside Markdown is not coloured by its own language. A line that has no end for what it opens (an unterminated string) is coloured to its end, or to the next line where the language allows. Input is never rejected: every scanner looks ahead a bounded distance and each character is read a bounded number of times, so a million-character line or binary noise costs time in proportion to its length. The kit's tests scan such inputs for every language.

### Differences from shadcn/ui

- `AccordionItem` takes its header text as `Title` (or the `title` slot) instead of a separate trigger and content part; `Breadcrumb` is shadcn/ui's `Breadcrumb` and `BreadcrumbList` in one; `PaginationLink` has a `Kind` where shadcn/ui has `PaginationPrevious` and `PaginationNext`.
- `Slider` has one thumb and no vertical orientation yet. The pointer drags only while it is over the slider's own box, because the page has no pointer capture.
- Where the kit's font is not installed the text falls back to the system sans; the sizes, spacing, radii and colours are shadcn/ui's, the glyph weights differ with the font.

## Overlays

Overlays are components drawn inside the page: positioned layers with `z-index: 50`, a backdrop for modals, anchored to their trigger by CSS. They are not
separate windows (`AppHost.ShowMenu` and `OpenWindow` remain the app's choice for OS menus). Each takes its trigger in the `trigger` slot and its content in the default slot:

```html
<Dialog Open="{Open}" OnOpenChange="{v => Open = v}" Id="edit">
  <template slot="trigger"><Button Variant="{ButtonVariant.Outline}">Edit profile</Button></template>
  <DialogHeader>
    <DialogTitle DialogId="edit">Edit profile</DialogTitle>
    <DialogDescription DialogId="edit">Make changes here.</DialogDescription>
  </DialogHeader>
  <Input Value="{Name}" OnValueChange="{v => Name = v}" />
  <DialogFooter><Button OnClick="{() => Open = false}">Save</Button></DialogFooter>
</Dialog>
```

| Component | Parameters | Notes |
|---|---|---|
| `Dialog` | `Open`, `OnOpenChange`, `Id`, `AriaLabel`, `Role`, `ShowCloseButton`, `CloseOnOutsideClick`, `MaxWidth`, `InitialFocus` (an `ElementRef`) | Modal. Parts: `DialogHeader`, `DialogTitle` and `DialogDescription` (both take `DialogId`, the dialog's `Id`, which names and describes the dialog), `DialogFooter`. Keeps its own state when the parent passes none. |
| `AlertDialog` | `Open`, `OnOpenChange`, `Id`, `InitialFocus` | A `Dialog` with `role="alertdialog"`, no close button and no dismissal by the backdrop; uses the `Dialog` parts. Put the least destructive button in `InitialFocus`. |
| `Popover` | `Open`, `OnOpenChange`, `Id`, `AriaLabel`, `Side`, `Align`, `SideOffset`, `Width`, `Flush`, `InitialFocus` | Any content. Panel is `role="dialog"`, non-modal. |
| `DropdownMenu` | `Model` (`MenuModel`), `Id`, `AriaLabel`, `Side`, `Align`, `SideOffset`, `Width` | Items: `DropdownMenuItem` (`Model`, `OnSelect`, `Destructive`, `Inset`, `Disabled`, `TextValue`, `CloseOnSelect`), `DropdownMenuCheckboxItem` (`Checked`, `OnCheckedChange`), `DropdownMenuRadioItem` (`Checked`, `OnSelect`); `DropdownMenuLabel`, `DropdownMenuSeparator`, `DropdownMenuShortcut`. The app owns the `MenuModel`, may open it from code and hears `OpenChanged`. |
| `Tooltip` | `Text`, `Id`, `Side`, `Align`, `DelayMs`, `Open` | The default slot is the element it describes. |
| `Toaster`, `Toast`, `ToastModel` | `Toaster.Model`, `AriaLabel`; `Toast.Show(title, description, variant, duration, actionLabel, onAction)`, `Toast.Success`, `Toast.Error`, `Toast.Dismiss` | Place one `Toaster` in the page. `Toast` writes to `ToastModel.Default`; give the `Toaster` its own `ToastModel` for a separate stack. Variants: default, success, info, warning, error. At most `MaxVisible` (3) messages show. |
| `UpdateBanner` | `State` (`Hidden`, `Available`, `Downloading`, `Ready`, `Failed`), `Version`, `Progress`, `Message`, `OnAction`, `OnDismiss` | The "Update available / Restart to update" strip for the app's updater ([updates.md](updates.md)). It only shows what it is given; the page calls the next updater step from `OnAction`. A polite live region. |
| `SelectBox`, `SelectItem`, `SelectGroup`, `SelectLabel`, `SelectSeparator`, `SelectModel` | `SelectBox`: `Model`, `Placeholder`, `Id`, `AriaLabel`, `TriggerId`, `Width`, `Disabled`, `Invalid`, `Size`, `Position`; `SelectItem`: `Model`, `Value`, `Text`, `Disabled` | `SelectModel` holds `Value` and `Open`. `Position.ItemAligned` (default) puts the chosen option over the trigger as shadcn/ui does; `Below` opens under it. Named `SelectBox` because `Select` is a Visual Basic keyword (CA1716). |
| `Sheet`, `SheetHeader`, `SheetTitle`, `SheetDescription`, `SheetFooter` | `Sheet`: `Open`, `OnOpenChange`, `Side` (`SheetSide.Right` default, `Top`, `Bottom`, `Left`), `Id`, `AriaLabel`, `ShowCloseButton`, `MaxWidth` (24rem, side sheets), `InitialFocus`; `SheetTitle` and `SheetDescription`: `SheetId` | A modal dialog attached to a window edge (the `Dialog`'s focus, Tab trap, Escape and backdrop behaviour; `role="dialog"`, `aria-modal`). Left and right sheets are 75% wide up to `MaxWidth`. The footer sits at the end of the panel. |
| `Drawer` | as `Sheet`, `Side` defaults to `Bottom`, `ShowCloseButton` to false | A sheet that floats 8 px off the window with 24 px corners and, at the bottom, a grab handle; it uses the sheet's parts and centres the header for top and bottom drawers. It does not follow a finger to dismiss. |
| `HoverCard` | `Open`, `Id`, `Side`, `Align`, `SideOffset`, `Width` (16rem), `OpenDelay` (700 ms), `CloseDelay` (300 ms) | The `trigger` slot is the element it hangs off. Opens after hovering or at once on keyboard focus; closes after the pointer leaves both, on Escape or when focus leaves. Supplementary: it never takes focus. |
| `ContextMenu` | `Model` (`MenuModel`), `Id`, `AriaLabel`, `Width`, `Native` | The `trigger` slot is the area; the default slot holds the `DropdownMenu` items. A right-click opens it at the pointer, the Menu key and Shift+F10 at the focused element (on the first item). `MenuModel.OpenAt(x, y)` opens it from code. `Native` is called with the position first: return true after showing the operating system's own menu (`Window.ShowContextMenuAsync` in OnePlatform) to skip the kit's. |
| `Menubar`, `MenubarMenu`, `MenubarModel` | `Menubar`: `AriaLabel`; `MenubarMenu`: `Bar`, `Model`, `Label`, `Disabled`, `Id`, `Width` | A bar of menus (`role="menubar"`, roving tab stop). Left and Right move between triggers, Down, Enter and Space open a menu on its first item, Up on its last; in an open menu Left and Right switch menus; hovering another trigger while one is open switches to it. Items are the `DropdownMenu` items sharing the menu's `Model`. |
| `NavigationMenu`, `NavigationMenuItem`, `NavigationMenuLink`, `NavigationMenuModel` | `NavigationMenuItem`: `Model`, `Label`, `Value`, `Href` (a link when set, else a trigger with a panel), `Active`, `Disabled`, `ContentWidth` (24rem), `OnSelect`, `OpenDelay` (200 ms), `CloseDelay` (150 ms); `NavigationMenuLink`: `Href`, `Active`, `OnSelect` | Disclosure navigation: a `nav` landmark, triggers with `aria-expanded`/`aria-controls`, links in the tab order. Enter, Space or Down opens a panel on its first link; Escape returns to the trigger; Left and Right move along the row. Inside a link, `nav-title` and `nav-description` classes style the title and the muted description. |
| `Command`, `CommandInput`, `CommandList`, `CommandEmpty`, `CommandGroup`, `CommandItem`, `CommandSeparator`, `CommandShortcut`, `CommandModel`, `CommandDialog` | `CommandModel`: `Search`, `Value`, `Loop`, `Filter`, `SearchChanged`, `ValueChanged`; `CommandItem`: `Model`, `Value`, `Keywords`, `Group`, `Disabled`, `Id`, `OnSelect`; `CommandGroup`: `Model`, `Heading`; `CommandDialog`: `Open`, `OnOpenChange`, `Model`, `AriaLabel`, `MaxWidth` | A command palette. The field is a combobox over an always-shown listbox with `aria-activedescendant`; Up and Down move the selection (skipping disabled items), Ctrl+Home and Ctrl+End jump, Enter runs it. Typing filters by substring or subsequence (not reordered); groups and separators hide when empty. An item names its group with `Group` equal to the group's `Heading`. `CommandDialog` shows it in a modal; it has no hotkey of its own. |
| `Combobox`, `ComboboxOption` | `Options`, `Value`, `OnValueChange`, `Open`, `OnOpenChange`, `Placeholder`, `EmptyText`, `Width`, `Disabled`, `Id`, `AriaLabel` | A text field with a list of suggestions: typing filters by label, Down and Up move the highlight, Enter picks, Escape closes and restores the picked text. `role="combobox"` with `aria-activedescendant` over a listbox; the picked option is `aria-selected` and shows a check. |

`Side` is `OverlaySide.Bottom`, `Top`, `Left` or `Right`; `Align` is `OverlayAlign.Start`, `Center` or `End`. The models (`MenuModel`, `SelectModel`, `ToastModel`) are not state of the
page that owns them: bind a trigger's `AriaExpanded` to a model's `Open` by bumping a `[State]` counter from the model's `Changed`, as `samples/KitGallery/OverlayGallery.cs` does.

**Behavior** follows the WAI-ARIA Authoring Practices.

- *Dialog and alert dialog* (modal dialog, alert dialog): focus moves into the dialog when it opens, to `InitialFocus` or else to the first control Tab reaches (the close button comes last), falling back to the dialog itself. Tab and
  Shift+Tab wrap from the last control to the first and back, using the document's tab order, so disabled, hidden and inert controls are skipped. Escape closes; a click on the backdrop closes a dialog but not an alert dialog. Closing returns
  focus to the control in the trigger that had it. `role="dialog"` or `"alertdialog"`, `aria-modal="true"`, `aria-labelledby`/`aria-describedby` from the parts.
- *Popover*: click toggles; opening focuses the first control in the panel (or the panel); Escape closes and returns focus; a click outside closes. Set `AriaHasPopup`, `AriaExpanded` and `AriaControls` on the trigger `Button`.
- *Dropdown menu* (menu button): click or Enter or Space opens (Enter and Space on the first item, a click on the menu itself); Down Arrow opens on the first item, Up Arrow on the last. Inside, Up and Down wrap,
  Home and End jump, a letter jumps to the next item whose `TextValue` starts with it (typing again within a second extends the prefix), Enter or Space runs the item, Escape and Tab close. Items are
  `tabindex="-1"` and take focus as the keys and the pointer move; closing returns focus to the trigger. Checkbox and radio items have `aria-checked`; a disabled item has `aria-disabled` and is skipped.
- *Select* (select-only combobox): the trigger is `role="combobox"` with `aria-expanded`, `aria-controls` and `aria-activedescendant` and keeps focus; the list is `role="listbox"` of `role="option"` with
  `aria-selected`. Arrow keys, Enter and Space open it on the chosen option; Up, Down, Home and End move the current option (the ends stop); letters jump; Enter and Space choose; Tab chooses and moves
  on; Escape closes. Typing a letter on the closed control chooses the matching option.
- *Tooltip*: hover (after `DelayMs`) and focus show it; the pointer leaving, focus leaving and Escape hide it. `role="tooltip"`; set the described element's `AriaDescribedBy` to the tooltip's `Id`.
- *Toasts*: the toaster is `role="region"` with `aria-live="polite"`; each message is `role="status"`.

**Timers.** The tooltip delay and the toast duration run on the host's clock (`UiContext.Scheduler`): the native host posts timer expiry to its loop, which sleeps until then, and the browser bridge uses `setTimeout`. A
`Toaster` tells its `ToastModel` the clock of the context it mounts in. `KitTimers.Scheduler` remains as a fallback for a host that sets none (`KitTimers.UseSystemTimers(post)` builds one); the context's clock wins when both exist.
With neither, a tooltip shows at once and a toast stays until it is dismissed.

**Placement.** The layer sits where its `Side` and `Align` say, by CSS. Once it is on screen the popover, dropdown menu and tooltip measure it and its anchor (`GetBoundingClientRect`) and the viewport and run `Placement.Resolve`:
a flip to the opposite side when the preferred side lacks room and the other has more, then a shift along the edge. A moved layer gets `data-side`, the class `placed` and `left`/`top` offsets from the anchor (a tooltip's arrow follows the
side it ended on). `SelectBox` slides its item-aligned list up or down to stay inside the window, and flips a list that opens below the trigger above it when that has more room (with a 5 px margin). Placement runs when the layer
opens, not again if the window is resized while it is open, and only on a host that answers layout queries (the reference document answers from boxes a test sets).

## Dates

| Component | Parameters | Notes |
|---|---|---|
| `Calendar`, `CalendarModel` | `Calendar`: `Model`, `Bordered`, `OnSelect`, `FocusRef` | A month grid in shadcn/ui's Calendar look. `Bordered` adds the border, radius and background of the docs page (leave it off inside a `Popover`). |
| `DatePicker` | `Model`, `Placeholder`, `Format`, `Width`, `TriggerId`, `Id`, `AriaLabel`, `Disabled` | An outline `Button` that shows the chosen date and opens a `Popover` holding a `Calendar`. `Format` is a .NET date format; without it one date shows as the culture's long date and a range as two short dates. |

`CalendarModel` is the state, shared like `SelectModel`: the app creates one and passes it as `Model`. `new CalendarModel()` picks one date (`Value`, a `DateOnly?`, with `ValueChanged`);
`new CalendarModel(CalendarMode.Range)` picks a range (`RangeStart`, `RangeEnd`, `SetRange`, `RangeChanged`: the first click starts it, the second completes it, a click before the start swaps them, a third starts over).
Dates are `DateOnly`, so there is no time zone to get wrong. Also on the model: `Month` (the first month on show), `Months` (1 to 3 side by side), `Focus` (the day the keys are on), `Today` (settable, so a screenshot or a test can pin it),
`Min`, `Max` and `Disabled` (a `Func<DateOnly, bool>` for dates that cannot be picked), `Culture`, and for a picker `Open` and `OpenChanged`. An unavailable day is dimmed, ignores clicks and Enter, and stays in the arrow keys' path
(`aria-disabled="true"`, as the date picker pattern asks); the arrows that would lead to months with only unavailable days are disabled.

**Names and order** come from `Culture` (default `CultureInfo.CurrentCulture`): month names, the narrowest day names, the first day of the week, the caption's `YearMonthPattern` and the day labels' long date. An app that runs in globalization-invariant
mode (this repo's samples do) has no other culture; the calendar then shows English names with the United States' order and a Sunday start instead of the invariant culture's year-first caption. Set `Culture` to a culture from
`CultureInfo.CreateSpecificCulture`, or to a modified copy of the invariant culture, to change that. Calendars whose year differs from the Gregorian one (Thai Buddhist, for instance) show the year of the culture's calendar in the captions and labels but pick by Gregorian `DateOnly`.

**Behavior** follows the WAI-ARIA Authoring Practices date picker dialog and grid patterns. The grid is `role="grid"` named by its month, with `role="row"`, `role="columnheader"` (with the full day name as its label) and `role="gridcell"` cells whose
`aria-selected` is `true` for the selected date or every day of the range; each cell holds a button named by the date, and today has `aria-current="date"`. One day (the one the keys are on, else the selection, else the first of the month) has
`tabindex="0"`; the arrow keys move a day or a week, Home and End go to the first and last day of the week, Page Up and Page Down a month, with Shift a year, and moving past the month on show shows the next. Enter and Space pick the focused day.
The previous and next buttons are plain buttons named "Go to the previous month" and "Go to the next month". The date picker's button has `aria-haspopup="dialog"` and `aria-expanded`; its panel is a non-modal `role="dialog"` that opens with focus on the chosen
day (else today), closes on Escape or a click outside and returns focus to the button, and for one date closes when a date is picked (a range stays open until both ends are picked).

Not in the kit's Calendar yet: the month and year drop-downs of shadcn/ui's `captionLayout="dropdown"`, week numbers, multiple selection and time of day.

## Data

`Table` and `ScrollArea` are the plain data components. They add no data-grid behavior; the app owns the data and says which rows are selected. For data too long to build in full, with sorting and selection, see [Long lists and tables](#long-lists-and-tables).

```html
<Table>
  <TableCaption>A list of your recent invoices.</TableCaption>
  <TableHeader>
    <TableRow><TableHead Width="100px">Invoice</TableHead><TableHead>Status</TableHead><TableHead Align="{CellAlign.End}">Amount</TableHead></TableRow>
  </TableHeader>
  <TableBody>
    <template each="{Invoices}" item="inv" key="{inv.Id}">
      <TableRow Selected="{inv.Id == Picked}">
        <TableCell Medium="true">{inv.Id}</TableCell><TableCell>{inv.Status}</TableCell><TableCell Align="{CellAlign.End}">{inv.Amount}</TableCell>
      </TableRow>
    </template>
  </TableBody>
  <TableFooter><TableRow><TableCell ColSpan="2">Total</TableCell><TableCell Align="{CellAlign.End}">{Total}</TableCell></TableRow></TableFooter>
</Table>

<ScrollArea Width="12rem" Height="18rem" Bordered="true" AriaLabel="Release tags">...long content...</ScrollArea>
```

| Component | Parameters | Notes |
|---|---|---|
| `Table` | `AriaLabel`, `AriaDescribedBy` | A `div` that scrolls sideways around a `table`. The parts are the HTML table elements one to one, so row and column semantics are the platform's. |
| `TableHeader`, `TableBody`, `TableFooter` | none | `thead`, `tbody`, `tfoot`. The last body row and the last footer row have no rule under them; the footer is a 50 % `--muted` band with a rule above it and medium text. |
| `TableRow` | `Selected` | `tr` with a `--border` rule under it. The pointer tints it `--muted` at 50 %; a selected row is `--muted` (also under the pointer) with `data-state="selected"` and `aria-selected="true"`. An unselected row carries neither attribute. |
| `TableHead` | `Align` (`CellAlign.Start`, `Center`, `End`), `Scope` (`TableScope.Col`, `Row`), `Width`, `ColSpan` | `th`, 40 px high, medium weight, one line. `Scope` is `col` unless set. `Width` is a CSS length that includes the 8 px side padding. |
| `TableCell` | `Align`, `Medium`, `ColSpan` | `td`, 8 px padding, one line. |
| `TableCaption` | none | `caption`, muted, 16 px below the rows; it names the table. |
| `ScrollArea` | `Direction` (`ScrollDirection.Vertical`, `Horizontal`, `Both`), `Width`, `Height`, `Bordered`, `AriaLabel` | A box that scrolls its content. `Width` and `Height` are CSS lengths; a vertical area needs a height (its own or its container's) to have anything to scroll. `Bordered` adds the 1 px `--border` and the `--radius-md` corners. |

**Scrolling** is the platform's: the wheel, touch, Page Up and Down, Home and End and the arrow keys act on the viewport as they do on any scrolling surface. The viewport is focusable (`tabindex="0"`), so a keyboard user can reach it; focus shows the 3 px `--ring` ring at 50 %. With `AriaLabel` it is a `region` of that name; without one it has no role. A scrollable area that holds focusable controls adds one Tab stop in front of them.

The table container (`overflow-x: auto`) scrolls a table that is wider than its space; as in shadcn/ui, cells do not wrap.

## Long lists and tables

`VirtualList` shows any number of rows and builds only the ones on screen, a few more on each side, and a row that has focus inside it. A hundred thousand rows cost what thirty do: the
scroll bar is the true size, the rows are placed by arithmetic, and a row's component is created when it comes into view and disposed when it leaves. `DataTable` is the same list with a heading
row and cells in columns. Both behave the same natively and in `browser-wasm`.

The data lives in a `VirtualListModel` (a count, the selection, the row the keys are on) or a `VirtualListModel<T>` over an `IReadOnlyList<T>`, which follows an `ObservableCollection<T>` by itself. The list
creates each row's content with `ItemTemplate`, a function from the row index to a component. This is the whole example, and the test mounts it:

```html
<VirtualList Model="{Contacts}" ItemTemplate="{Row}" RowHeight="40" Height="12rem" AriaLabel="Contacts" />
```

```csharp
using System.Collections.ObjectModel;
using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class ContactsHost
{
    public ContactsHost()
    {
        People = new ObservableCollection<Contact>(Enumerable.Range(0, 100_000).Select(i => new Contact(i, $"Contact {i}", $"contact{i}@example.com")));
        Contacts = new VirtualListModel<Contact>(People);
        Contacts.KeyBy(c => c.Id);
        Contacts.Selection = ListSelection.Many;
        Row = Contacts.Template(c => new ContactRow { Contact = c });
    }

    public ObservableCollection<Contact> People { get; }

    public VirtualListModel<Contact> Contacts { get; }

    public Func<int, Component> Row { get; }
}
```

with the row a markup component of its own:

```html
<div class="contact"><span class="name">{Contact.Name}</span><span class="email">{Contact.Email}</span></div>
```

| `VirtualList` | | |
|---|---|---|
| `Model` | `VirtualListModel` | Required. |
| `ItemTemplate` | `Func<int, Component>` | Required. `model.Template(item => new Row { Item = item })` builds it from a function of an item. |
| `RowHeight`, `Variable` | pixels, bool | A fixed height (default 36), or with `Variable` the height assumed for a row until it is built and measured. The scroll bar settles as rows are met; the rows on screen stay where they are when a row above them turns out taller or shorter. |
| `Overscan` | rows (6) | Rows always built beyond each edge of the view. While the list is scrolled it builds more in the direction of travel, so most wheel steps change nothing but the scroll offset. |
| `Height`, `Width` | CSS lengths | The list needs a height: 24 rem unless set, or `100%` in a box that has one. At most 400 rows are ever built, so a list with no height does not build its whole data. |
| `Bordered`, `AriaLabel` | | As `ScrollArea`. |
| `Highlight` | bool | Tint the row under the pointer when the list is not selectable (selectable lists always do). |

**The model.** `Count`; `Key` (a function from a row index to its identity, or null to use the index); `Selection` (`None`, `One`, `Many`); `Select`, `Toggle`, `SelectRange`, `SelectAll`, `ClearSelection`,
`IsSelected`, `SelectedKeys`; `ActiveIndex` and `SetActive`; `ScrollToIndex(index, alignment)`, which works before the row exists (rows are placed by arithmetic) and before the list is shown;
`FirstVisible`, `LastVisible` and `RenderedCount`; and the events `Changed`, `SelectionChanged` and `Activated` (Enter or double click). When data changes behind the model's back, say so:
`Inserted(index, count)`, `Removed(index, count)`, `Replaced(index, count)`, `Reset(count)` or `Invalidate()`; an `ObservableCollection<T>` says it itself.

**Rows are identified by `Key`.** With `model.KeyBy(item => item.Id)` a row keeps its component, its selection and its place on screen when rows are inserted or removed above it. With no key, the index is the identity,
and rows after a change are built again. Rows inserted or removed above the first visible row of a list that is scrolled away from the top do not move what is on screen; at the top, new rows show at the top.

**State lives in the model.** A row's component is disposed when it scrolls out of the built range, so keep what must last (the selection, the row the keys are on, the data) in the model or the app, not in the row. A row with focus inside it
(a text field in a cell, a button) is kept built while it has the focus.

**Keyboard and selection.** With `Selection` set, the list is a `listbox` of `option`s and takes the focus itself; the row the keys are on is named by `aria-activedescendant`, drawn with `--accent`, and with a 2 px `--ring` inset when focus is by keyboard. Up and Down move it, Page Up and Page Down by a page,
Home and End to the ends, and it scrolls into view across the edge of the built rows. In `One` mode the selection follows the keys; in `Many` mode Space toggles, Shift with a key or a click extends from the anchor row, Ctrl or Cmd with a click toggles and Ctrl+A selects every row. Enter selects and raises `Activated`.
Without selection the list is a `list` of `listitem`s and the same keys scroll it. Every row carries `aria-posinset` and `aria-setsize` (a grid's rows `aria-rowindex`, and the grid `aria-rowcount`), so assistive technology announces the true length.

### DataTable

```html
<DataTable Model="{Orders}" Columns="{Columns}" Height="14rem" AriaLabel="Orders" OnSort="{Sorted}" />
```

```csharp
using OneUI.Components;

namespace OneApp.Kit.Tests;

public sealed record Order(int Number, string Customer, decimal Amount);

public partial class OrdersHost
{
    private readonly List<Order> _orders = Enumerable.Range(1, 50_000).Select(i => new Order(i, $"Customer {i % 97}", i * 1.5m)).ToList();

    public OrdersHost()
    {
        Orders = new VirtualListModel<Order>(_orders) { Selection = ListSelection.One };
        Columns =
        [
            new DataColumn("Order", i => "#" + _orders[i].Number) { Width = "6rem", Sortable = true },
            new DataColumn("Customer", i => _orders[i].Customer) { Sortable = true },
            new DataColumn("Amount", i => "$" + _orders[i].Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)) { Width = "8rem", Align = CellAlign.End },
        ];
    }

    public VirtualListModel<Order> Orders { get; }

    public IReadOnlyList<DataColumn> Columns { get; }

    public string? SortedBy { get; private set; }

    private void Sorted(DataColumn column, ColumnSort direction)
    {
        SortedBy = column.Id + " " + direction;
        _orders.Sort((a, b) => (column.Id == "Order" ? a.Number.CompareTo(b.Number) : string.CompareOrdinal(a.Customer, b.Customer)) * (direction == ColumnSort.Ascending ? 1 : -1));
        Orders.Invalidate();
    }
}
```

| `DataTable` | | |
|---|---|---|
| `Model` | `VirtualListModel` | Required. `Selection` makes rows selectable as in a list. |
| `Columns` | `IReadOnlyList<DataColumn>` | Required. `new DataColumn(header, i => text)` with `Id`, `Width` (a CSS grid track: `8rem`, `20%`, `2fr`; default `1fr`), `Align`, `Sortable`, and `Cell` (`i => component`) for a cell that holds a badge, a button or a menu. |
| `RowHeight` | pixels (37) | A data row with its rule, as shadcn/ui's table row is. All rows have one height. |
| `Height`, `Width`, `Bordered`, `AriaLabel`, `MinWidth` | | `Bordered` is true by default, as shadcn/ui's data table is; below `MinWidth` the table scrolls sideways with its heading. |
| `SortColumn`, `SortDirection`, `OnSort` | | A sortable heading is a ghost button with the arrow icon. Pressing it raises `OnSort(column, direction)` (ascending first, then flipping) and shows the arrow at once; the app orders its data and calls `model.Invalidate()`. Pass `SortColumn` and `SortDirection` to show a sort the app chose. The sorted heading has `aria-sort`. |

The heading is a row of the same grid tracks as the data rows, 41 px with its rule, above the scrolling rows; its right padding is the scroll bar's width, so the columns line up, and it follows sideways scrolling.
The table is a `grid` with `role="row"` rows, `columnheader` headings and `gridcell` cells.

### Differences from shadcn/ui

- Rows are one height in `DataTable` and cells do not wrap (shadcn/ui's wrap by default). `VirtualList` rows can be of any height with `Variable`.
- The heading sits above the scrolling box instead of being `position: sticky` inside it, so it never scrolls with the rows and lays out the same natively and in the browser.
- Cells are a CSS grid of divs with ARIA roles, not a `table`: an element tree of a hundred thousand `tr`s is what this component avoids, and the scrolling rows are positioned boxes.
- No column resizing, no pagination and no checkbox column yet.

## Layout, forms and charts

Each is a markup component with `forward-attrs` (`class`, `style`, `data-*`, `aria-*`, native attributes and `on:` events reach the element you expect). Kinds of demo for all of them are on `KitGallery`'s layout page (`KitLayout` natively, `<oneui-layout>` in the browser).

| Components | Parameters | Behaviour |
|---|---|---|
| `Kbd`, `KbdGroup` | | A keycap and a row of them. |
| `Empty`, `EmptyHeader`, `EmptyMedia`, `EmptyTitle`, `EmptyDescription`, `EmptyContent` | `EmptyMedia.Variant` (`Default`, `Icon`) | The "nothing here yet" panel. |
| `Item` and `ItemMedia`, `ItemContent`, `ItemTitle`, `ItemDescription`, `ItemActions`, `ItemHeader`, `ItemFooter`, `ItemSeparator`, `ItemGroup` | `Item`: `Variant` (`Default`, `Outline`, `Muted`), `Size`, `Interactive` | A row with media, text and actions. |
| `ButtonGroup`, `ButtonGroupSeparator`, `ButtonGroupText` | `Orientation` | `role="group"`; joins the buttons' borders and radii. Groups nest. |
| `InputGroup` with `InputGroupAddon`, `InputGroupInput`, `InputGroupTextarea`, `InputGroupButton`, `InputGroupText` | | A field with addons inside its border; focus rings the whole group. A click on an addon that lands on no button or link focuses the field. |
| `Field` with `FieldLabel`, `FieldLegend`, `FieldGroup`, `FieldSet`, `FieldContent`, `FieldTitle`, `FieldDescription`, `FieldSeparator`, `FieldError` | `Field`: `Orientation`, `Invalid`, `Disabled` | Lays out a label, a control, a description and an error. `Orientation="Responsive"` goes side by side when the surrounding `FieldGroup` is at least 28rem wide. |
| `NativeSelect` | `Value`, `OnValueChange`, `Size`, `Id`, `Name`, `AriaLabel`, `Disabled`, `Required`, `Invalid` | The system's own `select` in the kit's look (on a phone, its picker). |
| `AspectRatio` | `Ratio` | A box that keeps its width-to-height ratio. |
| `InputOTP` | `Length`, `Value`, `Pattern`, `Groups`, `OnValueChange`, `OnComplete`, `Invalid`, `Disabled` | One real input (so paste, `autocomplete="one-time-code"` and assistive technology work) drawn as boxes. Typing appends, Backspace removes the last, a paste keeps what matches `Pattern`. |
| `ResizablePanelGroup`, `ResizablePanel`, `ResizableHandle`, `ResizableModel` | `Orientation`, `DefaultSize`, `MinSize`, `MaxSize`, `WithHandle` | The WAI-ARIA window splitter: a handle is `role="separator"` with `aria-valuenow`; arrow keys move it 5 %, Home and End go to the limits, dragging resizes. A `ResizablePanel` keeps the `id` written on it. |
| `Carousel`, `CarouselContent`, `CarouselItem`, `CarouselPrevious`, `CarouselNext`, `CarouselModel` | `Orientation`, `Loop`, `SlidesToShow` | Previous and Next buttons and the arrow keys; no drag or autoplay. |
| `Chart`, `ChartSeries` | `Kind` (`Area`, `Bar`, `Line`, `Pie`, `Donut`), `Categories`, `Series`, `Stacked`, `Curve`, `ShowGrid`, `ShowTooltip`, `ShowLegend`, `CenterValue`, `CenterLabel` | SVG charts coloured by `--chart-1`…`--chart-5`. Hover shows a tooltip; the data is also in a visually hidden table. |
| `SidebarProvider`, `Sidebar`, `SidebarModel` and its parts (`SidebarHeader`, `SidebarContent`, `SidebarFooter`, `SidebarGroup`, `SidebarMenu`, `SidebarMenuButton`, `SidebarMenuSub`, `SidebarTrigger`, `SidebarRail`, `SidebarInset`…) | `Sidebar`: `Side`, `Variant`, `Collapsible` (`Offcanvas`, `Icon`, `None`); `SidebarProvider`: `Width`, `WidthIcon`, `ShortcutKey` ("b"), `MobileBreakpoint` (768) | Collapsible navigation. The trigger and Ctrl or Cmd with the shortcut key toggle it; below the breakpoint it opens as a modal `Sheet`. `new SidebarModel(open)` and `OpenChanged` let an app keep the state in its settings. It is positioned inside its provider, not fixed to the window. |
| `Typography*` (headings, `TypographyP`, `TypographyBlockquote`, lists, inline code, lead, large, small, muted, table) | | The type scale as components. They add no margins, except that a `TypographyP` has 24 px above it unless it is its parent's first child. |

### Conversation and agent parts

| Components | Parameters | Behaviour |
|---|---|---|
| `Bubble`, `BubbleContent`, `BubbleButton`, `BubbleReactions`, `BubbleGroup` | `Bubble`: `Variant` (`Default`, `Secondary`, `Muted`, `Tinted`, `Outline`, `Ghost`, `Destructive`), `Align`; `BubbleReactions`: `Side`, `Align` | A bubble sizes to its text up to 80 % of the row; `Ghost` takes the row. `BubbleButton` is a real button for suggested replies. Reactions are `role="img"`: give them an `aria-label`. |
| `Message`, `MessageGroup`, `MessageAvatar`, `MessageContent`, `MessageHeader`, `MessageFooter` | `Message`: `Align` | A chat row with an avatar, a name, the surface and a footer; `End` mirrors the row. Presentational: put `role="log"` on the container. |
| `Marker`, `MarkerIcon`, `MarkerContent` | `Variant` (`Default`, `Border`, `Separator`) | An inline note, a bordered row or a labelled divider. Add `role="status"` for streaming text. |
| `Attachment`, `AttachmentMedia`, `AttachmentContent`, `AttachmentTitle`, `AttachmentDescription`, `AttachmentActions`, `AttachmentAction`, `AttachmentTrigger`, `AttachmentGroup` | `Attachment`: `State` (`Idle`, `Uploading`, `Processing`, `Error`, `Done`), `Size`, `Orientation` | A file card. The trigger covers the card behind the actions so both stay clickable. |
| `Trace`, `TraceLine`, `TraceDescription`, `TraceCollapsible` | `TraceLine`: `Status` (`Done`, `Running`, `Error`, `Pending`), `Title`; `TraceCollapsible`: `Title`, `Status`, `Open`, `OnOpenChange` | A list of agent steps with a status icon; a collapsible step is a disclosure button (`aria-expanded`) with its detail hanging under it. |
| `CodeBlock` | `Code`, `Title`, `Language`, `Highlight`, `LineNumbers`, `Wrap`, `Small`, `CanCopy`, `OnCopy` | Monospaced text on the muted surface with a copy button that calls `OnCopy` (the kit does not use the clipboard; the app does). `Language` (a name or file extension: `csharp`/`cs`, `js`, `ts`/`tsx`, `json`, `html`/`xml`/`svg`, `css`, `bash`/`sh`, `python`/`py`, `yaml`/`yml`, `sql`, `markdown`/`md`, `diff`/`patch`; anything else is plain) colours the code from the `--code-*` tokens; `Highlight="{false}"` turns it off. The text, copy and screen-reader reading are unchanged. A change to `Code` scans again from the first changed line, so a stream that grows at its end costs the new lines. Punctuation and operators keep the text colour. See *Syntax colours* below. |
| `MessageScroller` | `FollowOutput`, `ButtonLabel`, `AriaLabel`; `ScrollToEnd()`, `ContentChanged()` | A `role="log"` viewport that stays at the end while output streams in, leaves the reader where they scrolled, and shows a scroll-to-latest button. |
| `Questionnaire`, `QuestionnaireQuestion`, `QuestionnaireChoice` | `Questions`, `OnSubmit`, `SubmitLabel`, `AriaLabel` | One question at a time: single or multiple choice, freeform text, skipping, required questions, letter shortcuts (A, B, C). Reports a dictionary of question name to the values chosen. |
| `DirectionProvider` | `Direction` (`Ltr`, `Rtl`) | Sets `dir` for what is inside. |

### Differences from shadcn/ui

- The kit's parts use logical CSS properties (`margin-inline-start`, `inset-inline-end`, `border-start-start-radius`, `text-align: start`), so inside a `DirectionProvider` with `Rtl` spacing, offsets, corners and text alignment mirror as in the browser. Centring, symmetric boxes, popup placement, charts and the sidebar's `side` stay physical.
- `Chart` draws its lines in measured pixels (no `vector-effect`), has no horizontal bars, radar or radial charts, and its default colours are the published neutral theme's (orange and teal), not the site's blue.
- `Sidebar` is positioned inside its provider; it has no cookie, and no resize rail drag. `Resizable` has no collapsible panels. `Carousel` has no drag, swipe or autoplay.
- `CodeBlock` has no editor features (no selection by token, no folding); its colouring is the kit's own, from hand-written scanners, not a grammar engine; `MessageScroller` is told about new content with `ContentChanged()` instead of watching it; `Questionnaire` takes its questions as data instead of composed parts.
- `TraceLine` is not interactive; use `TraceCollapsible` for a step that expands, or put your own button around a line.
- `InputOTP` is one input with `Groups` (sizes) instead of `InputOTPGroup` and `InputOTPSlot` children.

## Differences from shadcn/ui

- The date picker's panel opens with focus on the chosen day (or today), as the WAI-ARIA date picker dialog asks; ui.shadcn.com's opens with focus on its previous-month button. The calendar is built from `div`s with grid roles, not a `table`, and has no month and year drop-down caption yet.
- Checkboxes and the icon buttons of the core components still use drawn marks and glyphs; the overlay icons (close, check, chevron, status icons) are inline SVG with `currentColor`.
- `Textarea` has no resize control: `resize` is not a property the renderer supports.
- The tabs' arrow keys move the selection but do not yet move focus to the new tab.
- An invalid input keeps its normal text colour; the docs example colours it through the surrounding field.
- Overlays are drawn inside the page, so an ancestor with `overflow: hidden` clips them; shadcn/ui draws them in a portal at the end of the document.
- A layer is placed when it opens and not again when the window is resized while it is open. A tooltip's arrow stays centred on the bubble when the bubble is shifted along the edge; shadcn/ui moves it to keep pointing at the trigger.
- Tab is trapped in a dialog only on a host that answers layout and focus queries (the native host and the browser bridge do).
- The page behind a modal is covered by the backdrop, which takes its clicks, and Tab is trapped inside; it is not marked `inert`, so assistive technology can still reach it by browsing.
- Dropdown, context and menubar menus have no submenus (ui.shadcn.com's have a Sub item), and radio items show a dot where the site's menus show a check. Nothing animates.
- A `ContextMenu` item list uses the `DropdownMenu` items, and a `MenubarMenu` needs its own `MenuModel`; the models are explicit because the kit has no ambient context. A `Sheet` or `Drawer` wraps a `Dialog`, so attributes passed to it do not reach the panel.
- `Command` filters but does not reorder by relevance; `Combobox` is the single-value input style of ui.shadcn.com's current docs (the popover-and-command version is a `Popover` holding a `Command`), with no multiple selection or chips. The hover card's rendered reference on the docs page is its right-to-left example, matched by computed style.
- A menubar's menu is as wide as its widest item (at least 9 rem); ui.shadcn.com's is 9 rem wide and wraps long labels.
- A toast is a plain card: no swipe to dismiss, no stacking animation, no pause on hover.
- `SelectBox` is the shadcn/ui `Select` (`Select` is a Visual Basic keyword). Its list is built with the page and hidden, so the trigger can show the chosen text. A list taller than 24 rem scrolls but is not scrolled to the chosen option, and opens below the trigger.
- A `Tooltip`, `Popover` and `DropdownMenu` cannot set `aria-expanded`, `aria-controls` or `aria-describedby` on the trigger you pass, because the kit does not own that element: set them on the trigger `Button` (`AriaHasPopup`, `AriaExpanded`, `AriaControls`, `AriaDescribedBy`).
- **`ScrollArea`'s scrollbar is the platform's thin one.** shadcn/ui hides the platform scrollbar and draws an overlay thumb (7 px, `--border`, fully rounded) that takes no room. The kit sets `scrollbar-width: thin` and `scrollbar-color: var(--border) transparent`, so the thumb has shadcn/ui's colour and a similar width, drawn the same way natively (OneRender) and in Chrome, but the bar takes 10 px of the content (a classic bar, with its small arrows), so content is 10 px narrower than in shadcn/ui. A component cannot read `scrollTop` or the sizes to draw its own thumb.
- `ScrollArea`'s viewport is `overflow: auto` on the scrolling axes only and clips the other; shadcn/ui's is `overflow: scroll` on both with the native scrollbar hidden.
- The comparison images show shadcn/ui's thumb (a pale bar at the right of the vertical example) and, in the horizontal example, real photographs where the gallery draws a grey placeholder; boxes and scroll sizes are equal.
- In the comparison the text of rows that hold an icon `Button` sits within 1 px of where it is in shadcn/ui (the boxes are equal); every other table capture is pixel-identical in both themes.
- Row hover and selection change colour at once; shadcn/ui eases the background over 150 ms.
- A `TableRow` is not interactive: it has no click or keyboard handler and takes no focus. Put a `Button`, `Checkbox` or link in a cell for that. `aria-selected` on a row only means something to assistive technology in a selectable grid, so set `Selected` only in tables that select.
- `Table` has no sortable headings, no pagination, no row virtualisation and no column resizing; sorting and virtual rows are `DataTable`'s, and the rest is the app's own state.
