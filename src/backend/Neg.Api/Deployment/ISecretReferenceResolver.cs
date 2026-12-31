namespace Neg.Api.Deployment;

public interface ISecretReferenceResolver
{
    string? Resolve(string? reference);
}
