using System.Reflection;
using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Tests;

public class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(ChatRegistry).Assembly;

    [Fact]
    public void Domain_ReferencedAssemblies_AreOnlyTheBaseLibrary()
    {
        IEnumerable<string> foreign = Domain.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !name.StartsWith("System.", StringComparison.Ordinal));

        Assert.Empty(foreign);
    }

    [Fact]
    public void Domain_PublicTypes_HaveNoPublicSetters()
    {
        IEnumerable<string> settable = Domain.GetExportedTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(property => property.SetMethod is { IsPublic: true } setter && !IsInitOnly(setter))
            .Select(property => $"{property.DeclaringType!.Name}.{property.Name}");

        Assert.Empty(settable);
    }

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier.Name == "IsExternalInit");
}
