namespace iFate.Tests.IpcMocks
{
    // Test-local provider that returns subscriber objects (test fakes) for MovementIpc adapter tests.
    internal interface ITestIpcProvider
    {
        object? GetSubscriber(string label);
        object? GetSubscriber(string label, int arity); // optional overload to choose by arity if needed
    }
}
