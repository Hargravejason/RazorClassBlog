using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RazorClassBlog;
using RazorClassBlog.EnumsandConstants;
using RazorClassBlog.EntityFramework;
using RazorClassBlog.Interfaces;
using RazorClassBlog.Services;
using RazorClassBlog.Web.Data;
using System.Text;
using System.Xml;

var builder = WebApplication.CreateBuilder(args);

// Add database contexts
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddDatabaseDeveloperPageExceptionFilter();
builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = false).AddEntityFrameworkStores<ApplicationDbContext>();

// Register RCL services
builder.Services.AddDbContext<CosmosBlogDbContext>(options =>
  options.UseCosmos(
    connectionString: builder.Configuration["Cosmos:ConnectionString"] ?? throw new InvalidOperationException("Connection string 'Cosmos:ConnectionString' not found."),
    databaseName: builder.Configuration["Cosmos:DatabaseName"] ?? throw new InvalidOperationException("Connection string 'Cosmos:DatabaseName' not found.")));
builder.Services.AddBlogging<CosmosBlogDbContext>(options =>
{
  options.PublicRoutePrefix = "/articles";              // default; change if you want a different public blog route
  options.PublicDisplayName = "Articles";               // default; change if you want a different public blog name
  options.SetBlogTypes<BlogType>();              // replace BlogType with a host-defined enum if needed
  options.BlogKey = "main";                             // default; change if you want multiple blogs later
  options.PublicPageSize = 5;                           // show 5 posts per page publicly
  options.AdminPageSize = 25;                           // show 25 in admin list
  options.RecentPostsCount = 4;                         // default number of posts in the reusable widget
  options.RecentPostsLayout = "horizontal";            // default layout in widget: "vertical" or "horizontal"
  options.DefaultOrganizationName = "Acme Aces";        // default author name if no user info available
  options.DefaultOrganizationImageURL = "https://cdn.AcmeAces.com/images/acme-aces-logo.png"; // default author image if no user info available
  options.PublicBaseUrl = builder.Configuration["Blogging:PublicBaseUrl"];
  //options.EnableAdminUi = false;                      // option to completely disable the admin UI - useful if you have a separate admin app
  //options.AdminRoles = new[] { "User", "BlogAdmin" }; // permssions to manage blog
  //options.ReaderRoles = new[] { "User", "Customer" }; // permission to be considered a "reader" (e.g. can comment)

  // when set, enables image upload functionality in the blog admin (and requires Azure Blob Storage account)
  options.BlobStorageConnectionString = builder.Configuration["Blogging:BlobStorageConnectionString"]; 
  // optional CDN base URL to build public image URLs (e.g. "https://cdn.example.com"). If not set, falls back to blob storage URL which may or may not be publicly accessible depending on your blob storage configuration.
  options.BlobStorageCdnBaseUrl = builder.Configuration["Blogging:BlobStorageCdnBaseUrl"]; 
  // optional container/folder path for blog images in blob storage (default: "blog-images"). Can be used to organize images within a container or specify a subfolder if using a flat blob storage structure.
  options.BlobStorageContainerPath = builder.Configuration["Blogging:BlobStorageContainerPath"] ?? "blog-images"; 

  // when true, allows posts that are already published to be previewed on the live site before they go live. When false, only unpublished posts can be previewed. 
  // this is useful to allow content editors to preview changes in the live site before its publically found.
  options.AllowPreviewOfPublishedPosts = true;

  options.PublicBaseUrl = builder.Configuration["Blogging:PublicBaseUrl"];
  options.SubscriptionConfirmationMessage = "Confirm your address to receive new articles.";
  options.SendEmailAsync = async (recipient, subject, htmlBody, cancellationToken) =>
  {
    Console.WriteLine($"Email sent to {recipient} with subject '{subject}'\n\n{htmlBody}");
  };
  options.SendEmailOnSubscription = async (subscriberEmail, cancellationToken) =>
  {
    Console.WriteLine($"New Blog Subscription: {subscriberEmail}");
  };
});

var app = builder.Build();

#region Setup Idenity roles in the system
using (var scope = app.Services.CreateScope())
{
  using (var dbContext = scope.ServiceProvider.GetRequiredService<IBlogDbContext>())
  {
    if(dbContext is CosmosBlogDbContext dbc)
      await dbc.Database.EnsureCreatedAsync();
  }
}

#endregion

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();  
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.MapGet("/sitemap.xml", async (HttpContext http, IBlogService blogService, CancellationToken ct) =>
{
  http.Response.ContentType = "application/xml; charset=utf-8";

  var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}";

  var settings = new XmlWriterSettings
  {
    Async = true,
    Indent = true,
    Encoding = Encoding.UTF8
  };

  await using var writer = XmlWriter.Create(http.Response.Body, settings);

  await writer.WriteStartDocumentAsync();
  await writer.WriteStartElementAsync(null, "urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");

  await foreach (var item in blogService.GetPublicSitemapItemsAsync(ct))
  {
    await writer.WriteStartElementAsync(null, "url", null);

    await writer.WriteElementStringAsync(null, "loc", null, baseUrl + item.RelativeUrl);
    await writer.WriteElementStringAsync(null, "lastmod", null, item.LastModifiedUtc.UtcDateTime.ToString("yyyy-MM-dd"));

    await writer.WriteEndElementAsync(); // </url>
  }

  await writer.WriteEndElementAsync(); // </urlset>
  await writer.WriteEndDocumentAsync();

  await writer.FlushAsync();
});

app.Run();


