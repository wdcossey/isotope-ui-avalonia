// A consumer of the devtools package (#63). tools/packaging/pack.mjs builds it against the packed packages alone and
// starts it with --isotope-devtools; then it speaks MCP to it over stdio: the tools list, a tree, a click and the next tree.
// A Release build, so UseDevtools() is called with no #if DEBUG here: the smoke test is the one place that wants it.
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

var builder = ReactorApp.CreateDefaultAppBuilder();
builder.UseDevtools();
return ReactorApp.Run(builder, "Isotope devtools smoke", Smoke.Counter, args, width: 300, height: 200);

static class Smoke
{
    public static Element Counter(RenderContext ctx)
    {
        var (count, setCount) = ctx.UseState(0);
        return VStack(
            TextBlock($"Clicked {count} times").AutomationId("count"),
            Button("Click", () => setCount(count + 1)).AutomationId("click"));
    }
}
