// Runs the README's action through the README's handler, off Windows.
using HelloOuro;
using HelloOuro.Actions;
using Ouro.Actions;

OuroReports.OnActionReport(report => Console.WriteLine($"{report.Action}: {report.Outcome}"));

var runtime = new OuroActionRuntime(OuroActions.Catalog, ShoppingHandler.Handle);
var added = await runtime.InvokeAsync(new OuroCall("add_shopping_list_item", new() { ["name"] = "oat milk" }, OuroDoor.Person));
var blank = await runtime.InvokeAsync(new OuroCall("add_shopping_list_item", new() { ["name"] = "" }, OuroDoor.Person));
Console.WriteLine($"{added.State}: {string.Join(", ", ShoppingHandler.Items)}");
Console.WriteLine($"{blank.State}: {blank.Summary}");
await OuroReports.ReportAction("add-item", () => runtime.InvokeAsync(new OuroCall("add_shopping_list_item", new() { ["name"] = "" }, OuroDoor.Person)));
