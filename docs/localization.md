# Localisation

Translated text, dates and numbers in the person's language, and a layout that turns around for Arabic and Hebrew. The strings are typed and checked
when you build; the language can change while the app runs. It comes with `RecursiveAI.OneApp.Core`, which `RecursiveAI.OneApp` and
`RecursiveAI.OneApp.Browser` reference, so it works natively and in the browser. `samples/Relay` has English and Arabic.

## Strings

One JSON object of strings per language, named by the language tag. The file with no tag is the neutral language, the one the app is written in
(`en` unless the project sets `OneAppNeutralCulture`):

```
Strings/Strings.json       { "nav.overview": "Overview", "page.deployment": "Deployment {id}" }
Strings/Strings.ar.json    { "nav.overview": "نظرة عامة", "page.deployment": "النشر {id}" }
```

```xml
<ItemGroup>
  <OneAppStrings Include="Strings/*.json" />
</ItemGroup>
```

A build step reads the files and writes one `Strings` class (named after the files) in your project's namespace into `obj/`, where the compiler picks it
up. Each key is a member: `nav.overview` is `Strings.Current.NavOverview`, and a key with `{name}` placeholders is a method that takes each placeholder as a string, named after it, in the order they first appear in the neutral text (`T.PageDeployment(id)`). Use them in markup like any other value:

```html
<h1 id="page-title">{T.NavOverview}</h1>
<main dir="{T.Dir}" lang="{T.Lang}"> … </main>
```

```csharp
var T = Strings.SetCulture(settings.Value.Language);   // null or unknown gives the neutral language
Strings.Changed += t => T = t;                          // a [State] assignment re-renders every binding that reads T
```

`Strings.Best(tag)` picks the supported language closest to a tag (`ar-EG` takes `ar`; unknown gets neutral), `Strings.Cultures` lists them, and
`Strings.For(tag)` gives a language's strings without switching. `{{` and `}}` write literal braces.

### Checked at build time

| Id | Severity | When |
|---|---|---|
| OAL0001 | error | A translation has a key that the neutral file does not. Add it to the neutral file or remove it. |
| OAL0002 | warning | A key has no translation in a language; the neutral text is shown there. |
| OAL0003 | error | A translation's placeholders differ from the neutral string's (`{id}` in one, `{name}` in the other). |
| OAL0004 | error | Two keys become the same member, or a key collides with a member of the class (`Date`, `Number`, `Lang`, …). |
| OAL0005 | error | A file is not one JSON object of strings (the message names the line). |
| OAL0006 | error | A key does not make a C# member name, a file name does not make a class name, or a string's braces are malformed. |
| OAL0007 | error | There are translations (`Strings.ar.json`) but no neutral `Strings.json`. |

Because every key must exist in the neutral file, a missing key in markup is an ordinary "no member `NavOverveiw`" compiler error. There are no plural
rules: write one key per form (`items.one`, `items.other`) and choose in code. Text that is built from pieces in your code belongs in a string with
placeholders, since word order differs between languages.

## Dates and numbers

`T.Date(value, "d")` and `T.Number(value, "N0")` format with the language's culture (`T.Culture` is the `CultureInfo`), so the same date reads in
Arabic digits and order for `ar` and as `12/11/2026` for `en-US` with no extra work. The culture data comes from the system's ICU, so see the next section.

## Right to left

`T.Dir` is `rtl` or `ltr` and `T.Lang` the tag; `T.IsRtl` is the same as a boolean; `TextDirection.IsRightToLeft(tag)` answers for any tag (Arabic,
Hebrew, Persian, Urdu and the other right-to-left scripts). Put them on the app's root element and the engine does the rest: text aligns to the
start, inline content and flex rows run from the right, and scrollbars move. Make your own CSS follow:

- use the logical properties: `margin-inline-start`, `padding-inline-end`, `inset-inline-start`, `border-inline-start`, `text-align: start`;
- put `flex-direction: row` in markup and let `dir` reverse it, rather than `row-reverse`;
- an arrow or chevron that means "back" or "next" needs `transform: scaleX(-1)` under `[dir=rtl]`; Relay's `.flip` class does it;
- a sidebar placed with `inset-inline-start` moves to the right by itself.

Relay's capture in Arabic shows the sidebar on the right, the back arrow turned around and Arabic digits in its dates.

## Globalization and size

The project template sets `InvariantGlobalization` to `true`. Then a build has no culture data: strings, direction and switching still work, but
`T.Date` and `T.Number` format as the invariant culture does and `CultureSupport.HasCultureData` is false. That keeps the app small and needs no
system library.

To get real dates and numbers, set `<InvariantGlobalization>false</InvariantGlobalization>`. The runtime then uses the system's ICU: it is part of
macOS and Windows, and Linux needs `libicu` installed (a .deb or AppImage does not bring it: say so in your install notes). Measured on the Hello
and Relay samples with NativeAOT on Linux: the executable grows by about 200 KB (45.41 to 45.61 MB for Hello, 46.60 to 46.78 MB for Relay), because
the data is the system's, not shipped with the app. On Android and iOS the system supplies it too. In the browser the culture data is part of the
runtime and the cost has not been measured; leave `InvariantGlobalization` on for a small download unless you need localised formatting.

## Choosing and keeping the language

Start from what the system says (`Strings.Best(CultureInfo.CurrentUICulture.Name)`), let the person override it in settings, and keep the choice in
a [settings store](settings.md). Relay does both: the first run follows the system, and the settings screen's language switch calls
`Strings.SetCulture`, which re-renders every bound text and flips `dir`. `Strings.SetCulture` also sets `CultureInfo.CurrentCulture`, `CurrentUICulture` and
their thread defaults, so `ToString()` and `string.Format` elsewhere in the app follow.
