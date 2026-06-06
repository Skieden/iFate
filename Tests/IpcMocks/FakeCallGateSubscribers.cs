using System;
namespace iFate.Tests.IpcMocks
{
    // Minimal fake implementations of ICallGateSubscriber interfaces used by IpcSubscriberHelper tests.
    internal sealed class FakeFuncSubscriber<TResult> : ICallGateSubscriber<TResult>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; } = false;
        private readonly Func<TResult> func;

        public FakeFuncSubscriber(Func<TResult> func, bool hasFunction = true)
        {
            this.func = func ?? throw new ArgumentNullException(nameof(func));
            this.HasFunction = hasFunction;
        }

        public TResult InvokeFunc()
        {
            if (!this.HasFunction) throw new InvalidOperationException("No function");
            return this.func();
        }

        public void InvokeAction()
        {
            throw new InvalidOperationException("No action");
        }
    }

    internal sealed class FakeFuncSubscriber<T1, TResult> : ICallGateSubscriber<T1, TResult>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; } = false;
        private readonly Func<T1, TResult> func;

        public FakeFuncSubscriber(Func<T1, TResult> func, bool hasFunction = true)
        {
            this.func = func ?? throw new ArgumentNullException(nameof(func));
            this.HasFunction = hasFunction;
        }

        public TResult InvokeFunc(T1 a1)
        {
            if (!this.HasFunction) throw new InvalidOperationException("No function");
            return this.func(a1);
        }

        public void InvokeAction(T1 a1)
        {
            throw new InvalidOperationException("No action");
        }
    }

    internal sealed class FakeFuncSubscriber<T1, T2, TResult> : ICallGateSubscriber<T1, T2, TResult>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; } = false;
        private readonly Func<T1, T2, TResult> func;

        public FakeFuncSubscriber(Func<T1, T2, TResult> func, bool hasFunction = true)
        {
            this.func = func ?? throw new ArgumentNullException(nameof(func));
            this.HasFunction = hasFunction;
        }

        public TResult InvokeFunc(T1 a1, T2 a2)
        {
            if (!this.HasFunction) throw new InvalidOperationException("No function");
            return this.func(a1, a2);
        }

        public void InvokeAction(T1 a1, T2 a2)
        {
            throw new InvalidOperationException("No action");
        }
    }

    internal sealed class FakeFuncSubscriber<T1, T2, T3, TResult> : ICallGateSubscriber<T1, T2, T3, TResult>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; } = false;
        private readonly Func<T1, T2, T3, TResult> func;

        public FakeFuncSubscriber(Func<T1, T2, T3, TResult> func, bool hasFunction = true)
        {
            this.func = func ?? throw new ArgumentNullException(nameof(func));
            this.HasFunction = hasFunction;
        }

        public TResult InvokeFunc(T1 a1, T2 a2, T3 a3)
        {
            if (!this.HasFunction) throw new InvalidOperationException("No function");
            return this.func(a1, a2, a3);
        }

        public void InvokeAction(T1 a1, T2 a2, T3 a3)
        {
            throw new InvalidOperationException("No action");
        }
    }

    internal sealed class FakeActionSubscriber<T1> : ICallGateSubscriber<T1, object>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; set; }
        private readonly Action<T1> action;

        public FakeActionSubscriber(Action<T1> action, bool hasAction = true)
        {
            this.action = action ?? throw new ArgumentNullException(nameof(action));
            this.HasAction = hasAction;
            this.HasFunction = false;
        }

        public object InvokeFunc(T1 a1)
        {
            if (!this.HasAction) throw new InvalidOperationException("No action");
            this.action(a1);
            return null!;
        }

        public void InvokeAction(T1 a1)
        {
            if (!this.HasAction) throw new InvalidOperationException("No action");
            this.action(a1);
        }
    }

    internal sealed class FakeActionSubscriber<T1, T2> : ICallGateSubscriber<T1, T2, object>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; set; }
        private readonly Action<T1, T2> action;

        public FakeActionSubscriber(Action<T1, T2> action, bool hasAction = true)
        {
            this.action = action ?? throw new ArgumentNullException(nameof(action));
            this.HasAction = hasAction;
            this.HasFunction = false;
        }

        public object InvokeFunc(T1 a1, T2 a2)
        {
            if (!this.HasAction) throw new InvalidOperationException("No action");
            this.action(a1, a2);
            return null!;
        }

        public void InvokeAction(T1 a1, T2 a2)
        {
            if (!this.HasAction) throw new InvalidOperationException("No action");
            this.action(a1, a2);
        }
    }

    internal sealed class FakeActionSubscriber<T1, T2, T3, T4> : ICallGateSubscriber<T1, T2, T3, T4, object>
    {
        public bool HasFunction { get; set; }
        public bool HasAction { get; set; }
        private readonly Action<T1, T2, T3, T4> action;

        public FakeActionSubscriber(Action<T1, T2, T3, T4> action, bool hasAction = true)
        {
            this.action = action ?? throw new ArgumentNullException(nameof(action));
            this.HasAction = hasAction;
            this.HasFunction = false;
        }

        public object InvokeFunc(T1 a1, T2 a2, T3 a3, T4 a4)
        {
            if (!this.HasAction) throw new InvalidOperationException("No action");
            this.action(a1, a2, a3, a4);
            return null!;
        }

        public void InvokeAction(T1 a1, T2 a2, T3 a3, T4 a4)
        {
            if (!this.HasAction) throw new InvalidOperationException("No action");
            this.action(a1, a2, a3, a4);
        }
    }
}
