using System;
namespace iFate.Tests.IpcMocks
{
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
    }
}
