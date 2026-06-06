using System;
using System.Collections.Generic;
using System.Linq;

namespace iFate.Services;

public sealed class ServiceContainer : IServiceProvider
{
    private readonly Dictionary<Type, object> services = new();

    public void Register<T>(T service) where T : class
    {
        this.services[typeof(T)] = service;
    }

    public object? GetService(Type serviceType)
    {
        return this.services.TryGetValue(serviceType, out var service) ? service : null;
    }

    public T GetRequiredService<T>() where T : class
    {
        if (this.services.TryGetValue(typeof(T), out var service))
        {
            return (T)service;
        }

        throw new InvalidOperationException($"Service of type {typeof(T).FullName} is not registered.");
    }
}
