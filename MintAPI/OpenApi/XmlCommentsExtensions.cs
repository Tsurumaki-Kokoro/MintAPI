using System.Reflection;
using Microsoft.AspNetCore.OpenApi;

namespace MintAPI.OpenApi;

public static class XmlCommentsExtensions
{
    /// <summary>将程序集 XML 注释添加到 OpenAPI 文档。</summary>
    public static OpenApiOptions AddXmlComments(this OpenApiOptions options, Assembly assembly)
    {
        var provider = XmlCommentsProvider.FromAssembly(assembly);
        options.AddOperationTransformer(new XmlCommentsOperationTransformer(provider));
        options.AddDocumentTransformer(new XmlCommentsDocumentTransformer(provider));
        return options;
    }
}
