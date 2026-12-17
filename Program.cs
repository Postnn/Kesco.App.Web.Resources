using Clayzor.Lib.Web.Controls.Components.Presence;
using Microsoft.AspNetCore.DataProtection;
using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.MedicalTests;
using Clayzor.Lib.Web.Controls;
using Clayzor.Lib.Web.Controls.Services;
using Clayzor.Lib.Web.Controls.Themes;
using Clayzor.Lib.Web.Settings;
using Kesco.App.Web.Resources.Components;
using Kesco.App.Web.Resources.Services;
using SoapCore;
using System.ServiceModel.Channels;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor.Extensions;
using MudBlazor.Extensions.Options;
using MudBlazor.Services;

var configDirectory = Environment.GetEnvironmentVariable("CLAYZOR_CONFIG");
ClayCorporateCulture.Apply(configDirectory);

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddClayDeployment(builder.Environment.ContentRootPath, configDirectory)
    .AddEnvironmentVariables();
builder.Configuration.RequireConnection(builder.Configuration["ClayGrid:Dynamic:ConnectionStringName"] ?? "DS_resource");
var claySettings = builder.Configuration.BindClaySettings();
builder.Services.AddSingleton(claySettings);
DapperColumnMapper.Initialize();

builder.Services.AddScoped<ClayErrorService>();
builder.Services.AddScoped<ISqlErrorHandler>(sp => sp.GetRequiredService<ClayErrorService>());
builder.Services.AddScoped<DbManager>(sp => new DbManager(claySettings.ConnectionString,
    sp.GetRequiredService<ISqlErrorHandler>(), impersonationIdentityResolver: () => ClaySqlWindowsIdentity.ResolveAsync(sp)));
DbManager NamedDatabase(IServiceProvider scope, string name) =>
    new(builder.Configuration.RequireConnection(name), scope.GetRequiredService<ISqlErrorHandler>(),
        impersonationIdentityResolver: () => ClaySqlWindowsIdentity.ResolveAsync(scope));
builder.Services.AddKeyedScoped<DbManager>("DS_user", (scope, _) => NamedDatabase(scope, "DS_user"));
builder.Services.AddKeyedScoped<DbManager>("DS_person", (scope, _) => NamedDatabase(scope, "DS_person"));
builder.Services.AddTransient(scope => new Clayzor.Lib.Web.DBSelect.Persons.PersonSelectDataSource(
    NamedDatabase(scope, "DS_person")));
builder.Services.AddTransient(scope => new Clayzor.Lib.Web.DBSelect.Equipment.ResourceSelectDataSource(
    NamedDatabase(scope, "DS_resource")));
builder.Services.AddScoped<Clayzor.Lib.Entities.Resources.ResourceDetails>();
builder.Services.AddScoped(scope => new Clayzor.Lib.Web.DBSelect.Employees.EmployeeSelectDataSource(
    scope.GetRequiredKeyedService<DbManager>("DS_user")));
builder.Services.AddSoapCore();
builder.Services.AddScoped<IResourceSoapService, ResourceSoapService>();
builder.Services.AddClayEntityPresence();
builder.Services.AddScoped<ClayDbReconnectService>();
builder.Services.AddScoped<ClayFormWindowService>();
builder.Services.AddSingleton<ClayDialogRegistry>();
builder.Services.AddClayTree(builder.Configuration);
builder.Services.AddScoped<Clayzor.Lib.Web.Controls.Components.Tree.State.ClayTreeMemoryStateStore>();
var draftSettings = builder.Configuration.BindClayDraftSettings();
builder.Services.AddSingleton(draftSettings);
builder.Services.AddScoped<ClayDraftService>();

builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
builder.Services.AddAuthorization(options => options.FallbackPolicy = options.DefaultPolicy);
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddInventoryThemePreferences(async sp =>
    (await sp.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync()).User,
    sp => new ClayAppSettings { ConnectionString = sp.GetRequiredService<IConfiguration>().RequireConnection("DS_user") });

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddMudExtensions(cfg => cfg.WithDefaultDialogOptions(d =>
{
    d.DragMode = MudDialogDragMode.Simple;
    d.Animations = [];
    d.AnimateClose = false;
}));
builder.Services.AddHttpContextAccessor();

if (builder.Configuration["ClayKeys:Directory"] is { Length: > 0 } keys)
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keys))
        .SetApplicationName("Kesco.App.Web.Resources");
}

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseClayStaticFiles();
app.UseAntiforgery();
app.UseAuthentication();
app.UseAuthorization();
if (draftSettings.Enabled)
    DraftKeyEndpoint.Map(app);
app.MapClayDialogResult();
((IEndpointRouteBuilder)app).UseSoapEndpoint<IResourceSoapService>(options =>
{
    options.Path = "/srv.asmx";
    options.UseLegacyWsdlNaming = true;
    options.SoapSerializer = SoapSerializer.XmlSerializer;
    options.EncoderOptions =
    [
        new SoapEncoderOptions { BindingName = "srvSoap", PortName = "srvSoap", MessageVersion = MessageVersion.Soap11 },
        new SoapEncoderOptions { BindingName = "srvSoap12", PortName = "srvSoap12", MessageVersion = MessageVersion.CreateVersion(System.ServiceModel.EnvelopeVersion.Soap12, AddressingVersion.None) }
    ];
    options.HttpPostEnabled = false;
    options.HttpsPostEnabled = false;
});
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
