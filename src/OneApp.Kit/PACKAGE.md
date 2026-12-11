# RecursiveAI.OneApp.Kit

A component kit for OneApp and OneUI apps, styled after shadcn/ui, written as OneUI markup components that run natively and in the browser: button, input, textarea, label, checkbox, switch, card, badge, separator, avatar, tabs, dialog, alert dialog, popover, dropdown menu, tooltip, toast, select, table, scroll area, calendar and date picker. The look follows the rendered output and published design tokens of [shadcn/ui](https://ui.shadcn.com) (its theming variables, radius, spacing and typography, light and dark). The kit is an independent implementation and is not affiliated with or endorsed by shadcn/ui.

The package depends only on RecursiveAI.OneUI, so the same components run in a native OneApp window and in the browser through RecursiveAI.OneApp.Browser. Apps theme the kit by overriding its CSS custom properties.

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

Wrap the page in `Theme`, which declares the tokens, paints the background and sets the base text style. Parameters are typed; callbacks are `Action` or `Action<T>` parameters. [docs/kit.md](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/kit.md) lists the tokens, every component's parameters and where the kit differs from shadcn/ui.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
