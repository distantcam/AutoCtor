using AutoCtor;

[ServiceProvider]
[Transient(typeof(IStaticAbstract), typeof(StaticAbstractImplementation))]
public sealed partial class StaticAbstractInterfaceProvider;

public interface IStaticAbstract
{
    static abstract void Method();
}

public class StaticAbstractImplementation : IStaticAbstract
{
    public static void Method() { }
}
