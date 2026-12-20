namespace ScriptFoundry.Tests;

public static class ContextSourceTestConfigurations
{
    public const string NamespaceName = "ScriptFoundryContext_Expected";

    public static IReadOnlyDictionary<string, ScriptContextSchemaConfiguration> ConfigurationsByName { get; } = new Dictionary<string, ScriptContextSchemaConfiguration>
    {
        ["root-members-with-everything"] = new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            RootMembersAreContextMembers = true,
            NamesKeptOffTheContext = ["kept"],
            Variables =
            [
                new ScriptVariableDefinition("quantity", typeof(double)),
                new ScriptVariableDefinition("status", typeof(string), true),
                new ScriptVariableDefinition("kept", typeof(double)),
                new ScriptVariableDefinition("Written", typeof(double)),
                new ScriptVariableDefinition("player.stats.score", typeof(double)),
                new ScriptVariableDefinition("player.stats.target", typeof(double), true),
                new ScriptVariableDefinition("player.profile.name", typeof(string)),
                new ScriptVariableDefinition("orders.*.amount", typeof(double), true),
                new ScriptVariableDefinition("orders.*.note", typeof(string)),
                new ScriptVariableDefinition("class", typeof(int))
            ],
            HostNodes =
            [
                new ScriptHostNodeDefinition("orders", typeof(SchemaTestCollection)),
                new ScriptHostNodeDefinition("orders.*", typeof(SchemaTestInstance))
            ],
            Functions =
            [
                new ScriptContextFunctionDefinition("scale", [new ScriptParameter("value", typeof(double)), new ScriptParameter("factor", typeof(double))], typeof(double)),
                new ScriptContextFunctionDefinition("label", [], typeof(string))
            ]
        },
        ["generic-base-without-functions"] = new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(GenericSchemaContext<>),
            Variables =
            [
                new ScriptVariableDefinition("quantity", typeof(double)),
                new ScriptVariableDefinition("status", typeof(double), true),
                new ScriptVariableDefinition("hidden.cards", typeof(string))
            ]
        },
        ["slots-and-custom-accessors"] = new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            ReadMethodName = "ReadVariable",
            WriteMethodName = "WriteVariable",
            Variables =
            [
                new ScriptVariableDefinition("a", typeof(double)) { Slot = 0 },
                new ScriptVariableDefinition("b.c", typeof(double), true) { Slot = 1 },
                new ScriptVariableDefinition("b.d", typeof(long))
            ]
        }
    };
}
