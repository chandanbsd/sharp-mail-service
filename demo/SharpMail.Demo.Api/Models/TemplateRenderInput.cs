using System.ComponentModel.DataAnnotations;

namespace SharpMail.Demo.Api.Models;

public sealed record TemplateRenderInput(
    [Required] string TemplateKey,
    [Required] Dictionary<string, string> Model,
    string[]? SensitiveKeys = null);
