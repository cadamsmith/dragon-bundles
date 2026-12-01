using Microsoft.AspNetCore.Mvc;

namespace CoreSite.Controllers;

public class HomeController : Controller
{
    [HttpGet]
    public IActionResult Index() => View();
}
