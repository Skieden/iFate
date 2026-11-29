namespace iFate.Tests.IpcMocks
{
    // Minimal local interfaces that mimic the Dalamud ICallGateSubscriber shapes used by tests.
    public interface ICallGateSubscriber<TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc();
        void InvokeAction();
    }

    public interface ICallGateSubscriber<T1, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 a1);
        void InvokeAction(T1 a1);
    }

    public interface ICallGateSubscriber<T1, T2, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 a1, T2 a2);
        void InvokeAction(T1 a1, T2 a2);
    }

    public interface ICallGateSubscriber<T1, T2, T3, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 a1, T2 a2, T3 a3);
        void InvokeAction(T1 a1, T2 a2, T3 a3);
    }

    public interface ICallGateSubscriber<T1, T2, T3, T4, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 a1, T2 a2, T3 a3, T4 a4);
        void InvokeAction(T1 a1, T2 a2, T3 a3, T4 a4);
    }
}
