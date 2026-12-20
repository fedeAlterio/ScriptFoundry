namespace ScriptFoundry.Tests.Exceptions;

public sealed class TestServiceException : InvalidOperationException
{
    private TestServiceException() : base("service failure")
    {
    }

    public static TestServiceException CreateFailure()
    {
        return new TestServiceException();
    }
}
