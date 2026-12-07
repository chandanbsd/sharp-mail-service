using System.Text.Encodings.Web;
using Fluid;
using Fluid.Values;
using SharpMail.Data.Models;

namespace SharpMail.Renderer.Liquid.Rendering;

/// <summary>A secret in a Liquid model. A template can output it, and can do nothing else with it.</summary>
internal sealed class SensitiveFluidValue(
    SensitiveValue secret) : FluidValue
{
    public override FluidValues Type => FluidValues.String;

    public override ValueTask WriteToAsync(IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        output.Write(encoder.Encode(secret.ToString()));
        return ValueTask.CompletedTask;
    }

    public override bool Equals(FluidValue other) => throw OutputOnly();

    public override bool ToBooleanValue(TemplateContext context) => throw OutputOnly();

    public override decimal ToNumberValue(TemplateContext context) => throw OutputOnly();

    public override string ToStringValue(TemplateContext context) => secret.ToString();

    public override object ToObjectValue(TemplateContext context) => throw OutputOnly();

    public override ValueTask<bool> ContainsAsync(FluidValue value, TemplateContext context) => throw OutputOnly();

    public override bool Equals(object? obj) => ReferenceEquals(this, obj);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    private static InvalidOperationException OutputOnly() =>
        new("A sensitive value can only be output. It cannot be compared, tested or used in a condition.");
}
