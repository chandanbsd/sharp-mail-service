using System.Text.Json.Serialization;
using SharpMail.Demo.Api.ErrorHandling;
using SharpMail.Demo.Business.Extensions;
using SharpMail.Demo.Data.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<EmailRequestExceptionHandler>();

// The API is the composition root. The controllers receive the workflow, while the host selects a sink.
builder.Services.AddAuditedEmailWorkflow();
builder.Services.AddMailpitEmailTransport(builder.Configuration);
builder.Services.AddDemoAuditSink(builder.Configuration, builder.Environment.IsDevelopment());

var app = builder.Build();

app.UseExceptionHandler();
app.MapOpenApi();
app.MapControllers();

await app.RunAsync();
