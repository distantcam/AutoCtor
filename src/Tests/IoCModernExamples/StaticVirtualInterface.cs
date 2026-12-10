using AutoCtor;

[ServiceProvider]
[Transient(typeof(IStaticVirtual), typeof(StaticVirtualImplementation))]
public sealed partial class StaticVirtualInterfaceProvider;

public interface IStaticVirtual
{
    static virtual void Method() { }
}

public class StaticVirtualImplementation : IStaticVirtual
{
    public static void Method() { }
}
