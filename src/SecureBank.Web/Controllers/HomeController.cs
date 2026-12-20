using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Web.Models;

namespace SecureBank.Web.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;

    public HomeController(ILogger<HomeController> logger)
    {
        _logger = logger;
    }

    public IActionResult Index()
    {
        return View();
    }

    public IActionResult About()
    {
        return View();
    }

    public IActionResult Services()
    {
        return View();
    }

    public IActionResult PersonalBanking()
    {
        return View();
    }

    public IActionResult BusinessBanking()
    {
        return View();
    }

    [HttpGet]
    public IActionResult Contact()
    {
        return View(new ContactFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Contact(ContactFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        TempData["ContactSuccess"] = $"Thank you, {model.FullName}. Your inquiry regarding \"{model.Subject}\" has been received by our demo support team.";
        return RedirectToAction(nameof(Contact));
    }

    public IActionResult FAQ()
    {
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult HandleStatusCode(int code)
    {
        Response.StatusCode = code;
        ViewBag.StatusCode = code;
        return View("StatusCode");
    }
}
