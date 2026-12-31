// Ouro Shop's one handler. The buttons, the App Actions and the MCP server all reach it through OuroActionRuntime,
// which has already checked the input, refused a person-only action at an agent door and asked the person about a
// consequential one. Synthetic: it keeps the list in memory, so the app and the MCP server, two processes, each have
// their own; and it shares and orders nothing.
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace OuroShop;

/// <summary>One thing on the shopping list. The detail is what the row says under its name, or nothing.</summary>
public sealed record ShoppingItem(string Id, string Name, string Detail);

public static class ShoppingHandler
{
    private static readonly Lock Gate = new();
    private static readonly List<ShoppingItem> List = [new("item_1", "Oat milk", "2 cartons"), new("item_2", "Eggs", "A dozen"), new("item_3", "Lemons", "For the orzo")];

    /// <summary>What is on the list now, oldest first.</summary>
    public static IReadOnlyList<ShoppingItem> Items { get { lock (Gate) return List.ToArray(); } }

    public static Task<JsonObject> Handle(OuroActionInfo action, JsonObject input, CancellationToken cancellation) => Task.FromResult(action.Id switch
    {
        "add_shopping_list_item" => Add(input["name"]!.GetValue<string>().Trim(), input["quantity"]?.ToJsonString() ?? ""),
        "share_shopping_list" => new JsonObject(),
        "place_grocery_order" => new JsonObject(),
        _ => throw new ArgumentException($"{action.Id}: the handler has no case for it."),
    });

    private static JsonObject Add(string name, string quantity)
    {
        // A required text may still be empty: the declaration says there is one, and the handler says what one has to be.
        if (name == "") throw new ArgumentException("Give the item a name, such as oat milk.");
        lock (Gate)
        {
            var item = new ShoppingItem($"item_{List.Count + 1}", name, quantity);
            List.Add(item);
            return new JsonObject { ["id"] = item.Id };
        }
    }
}
