using Sky简谱转换;

var builder = WebApplication.CreateBuilder(args);

// 站长口令等本机密钥放在未提交的 appsettings.Local.json（或环境变量）里，
// 不要写回已公开的 appsettings.json。
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddSingleton<ScoreLibraryStore>();

// 允许上传较大的 Sky Studio JSON 文件。
// 某些 Visual Studio/F5 调试宿主会把 multipart 上传限制在约 64KB，
// 超过后连接会被直接关闭，浏览器就会一直显示加载中。
const long UploadLimitBytes = 128L * 1024 * 1024;
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = UploadLimitBytes;
    options.ValueLengthLimit = int.MaxValue;
    options.MultipartHeadersLengthLimit = int.MaxValue;
    // 默认超过 64KB 会把上传缓存到临时文件；某些受限运行环境（沙箱/服务账号）没有
    // 临时目录写权限，导致上传大文件失败。这里改成先放在内存里，避免写临时文件。
    options.MemoryBufferThreshold = (int)UploadLimitBytes;
    options.BufferBodyLengthLimit = UploadLimitBytes;
});
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = UploadLimitBytes;
});

// Session：改设置后再次“生成谱面”时，沿用上次上传的乐谱/背景图，不用重新上传。
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// 为了局域网/朋友访问方便，默认走 HTTP（HTTPS 证书无法在朋友机器上生效）。
// 如果本地用 Visual Studio 的 https profile 启动，仍然会直接打开 https 地址。
app.UseRouting();

app.UseSession();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
