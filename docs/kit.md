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

The markup compiler finds the components a template uses only in the assembly it compiles. Until it reads them from referenced assemblies, a project that uses the kit
compiles the kit's files itself with `<Import Project=".../src/OneApp.Kit/KitSources.props" />` (the gallery and the tests do). A package reference replaces that later.

## Tokens

Taken from the theming page of ui.shadcn.com, <https://ui.shadcn.com/docs/theming> ("Default Theme CSS", neutral base colour), on 2026-11-29. The names and values are the
published ones; `--radius-sm` to `--radius-4xl` are the scale the page derives from `--radius`. `Theme.css` declares them on `.theme` (light) and `.theme.dark`.
`--font-sans` and `--font-mono` are the kit's own: Geist first, then the system fonts. The kit does not ship font files.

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

The live ui.shadcn.com site shows pure black for light `--foreground`, `--card-foreground`, `--popover-foreground` and `--primary` (its own site theme), where the page above publishes
`oklch(0.145 0 0)` and `oklch(0.205 0 0)`. The kit follows the published values.

## Components

All members are for the UI thread. Form controls take `Id`, so a `Label` with `For` activates them, and `Disabled`, which dims the control to 50 %, blocks its events and takes it out of
the Tab order. Focus is a 3 px ring of `--ring` at 50 % (`:focus-visible`). An invalid control gets the destructive border and a 20 % ring (40 % in dark).

| Component | Parameters | Notes |
|---|---|---|
| `Theme` | `Dark` | Root of a themed subtree. |
| `Button` | `Variant` (`Default`, `Secondary`, `Destructive`, `Outline`, `Ghost`, `Link`), `Size` (`Default`, `Xs`, `Sm`, `Lg`, `Icon`, `IconXs`, `IconSm`, `IconLg`), `Disabled`, `Type`, `Id`, `AriaLabel`, `OnClick` | The content is the label. An icon size needs `AriaLabel`. |
| `Input` | `Value`, `Type`, `Placeholder`, `Id`, `Name`, `AriaLabel`, `Disabled`, `ReadOnly`, `Required`, `Invalid`, `OnValueChange` | Two-way: pass `Value` and `OnValueChange`. |
| `Textarea` | as `Input`, without `Type` | At least 64 px high. |
| `Label` | `For` | A `label` element. |
| `Checkbox` | `Checked`, `Disabled`, `Invalid`, `Id`, `AriaLabel`, `OnCheckedChange` | A `button` with `role="checkbox"`; click and Space flip it. Keeps its own state when the parent passes none. |
| `Switch` | `Checked`, `Disabled`, `Size` (`Default`, `Sm`), `Id`, `AriaLabel`, `OnCheckedChange` | A `button` with `role="switch"`. |
| `Card`, `CardHeader`, `CardTitle`, `CardDescription`, `CardAction`, `CardContent`, `CardFooter` | `Card.Size` (`Default`, `Sm`), `CardFooter.Vertical` | The footer runs to the card's edge. |
| `Badge` | `Variant` (`Default`, `Secondary`, `Destructive`, `Outline`, `Ghost`, `Link`) | |
| `Separator` | `Orientation`, `Decorative` | `role="separator"` with `aria-orientation`, or `role="none"` when decorative. |
| `Avatar` | `Src`, `Alt`, `Fallback`, `Size` (`Default`, `Sm`, `Lg`) | The initials sit behind the picture and stay if it fails to load. |
| `Tabs`, `TabsList`, `TabsTrigger`, `TabsContent` | every part takes `Model` (a `TabsModel`); `TabsTrigger` and `TabsContent` take `Value`; `TabsTrigger` takes `Disabled` and `Line`; `TabsList` takes `Variant` (`Default`, `Line`) | The app owns the `TabsModel`, may set `Model.Value`, and hears changes on `ValueChanged`. |

Keyboard follows the WAI-ARIA Authoring Practices. Buttons, checkboxes and switches are `button` elements, so Enter and Space activate them the way the engine activates any button.
Tabs: the selected trigger has `tabindex="0"` and `aria-selected="true"`, the others `tabindex="-1"`. Left and Right (Up and Down for a vertical model) move to the next or previous
enabled tab and wrap; Home and End go to the first and last; the selection follows the key. Panels are `role="tabpanel"` and exist only for the selected tab.

## Differences from shadcn/ui

- No icons. The template has no inline SVG yet, so the checkbox mark is two borders on a turned box and icon buttons take a glyph character.
- `Textarea` has no resize control: `resize` is not a property the renderer supports.
- The arrow keys move the tab selection but cannot also move focus to the new tab, because a component cannot ask for focus yet.
- An invalid input keeps its normal text colour; the docs example colours it through the surrounding field.
- Overlays (dialog, popover, menus, tooltip, toast, select) and data components (table, scroll area) are separate parts of the kit.
