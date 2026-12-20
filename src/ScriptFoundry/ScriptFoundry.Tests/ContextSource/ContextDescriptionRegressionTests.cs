namespace ScriptFoundry.Tests;

public sealed class ShadowedArrayHost
{
    public int[] Values => [];

    public int Count => 0;
}

public sealed class ContextDescriptionRegressionTests
{
    [Fact]
    public void AHostMemberHiddenByAChildPathIsNotDescribed()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("host.Values", typeof(double))],
            HostNodes = [new ScriptHostNodeDefinition("host", typeof(ShadowedArrayHost))]
        });

        Assert.NotNull(schema.ContextType);
    }

    [Fact]
    public void AnAccessorNameTheContextDoesNotUseIsNotValidated()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            WriteMethodName = "bad-name",
            Variables = [new ScriptVariableDefinition("quantity", typeof(double))]
        });

        Assert.NotNull(schema.ContextType);
    }
}
