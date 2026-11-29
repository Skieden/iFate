using System;

namespace Dalamud.Plugin.Ipc
{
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
        TResult InvokeFunc(T1 arg1);
        void InvokeAction(T1 arg1);
    }

    public interface ICallGateSubscriber<T1, T2, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 arg1, T2 arg2);
        void InvokeAction(T1 arg1, T2 arg2);
    }

    public interface ICallGateSubscriber<T1, T2, T3, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 arg1, T2 arg2, T3 arg3);
        void InvokeAction(T1 arg1, T2 arg2, T3 arg3);
    }

    public interface ICallGateSubscriber<T1, T2, T3, T4, TResult>
    {
        bool HasFunction { get; }
        bool HasAction { get; }
        TResult InvokeFunc(T1 arg1, T2 arg2, T3 arg3, T4 arg4);
        void InvokeAction(T1 arg1, T2 arg2, T3 arg3, T4 arg4);
    }
}
