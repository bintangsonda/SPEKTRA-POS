using IDS.GeneralTable;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IDS.Web.UI.Controllers
{
    [Area("GeneralTable")]
    public class MainboardController : IDS.Web.UI.Controllers.MenuController
    {
        private readonly IHttpContextAccessor _contextAccessor;
        private string sUser;
        private string sUserGroup;
        private string sBranchCode;
        private string sHO;
        public MainboardController(IHttpContextAccessor contextAccessor) : base(contextAccessor)
        {
            _contextAccessor = contextAccessor;
            sUser = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_ID);
            sUserGroup = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_GROUP_CODE);
            sBranchCode = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_BRANCH_CODE);
            sHO = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_BRANCH_HO_STATUS);
        }

        // GET: GeneralTable/DashboardStatistic
        public ActionResult Index(DateTime? dateFrom,
            DateTime? dateTo,
            string branchCode = "")
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            var branch = sBranchCode;

            // Pengguna non-super admin tetap dikunci ke cabangnya sendiri.
            bool isAdmin = sUserGroup == "SuAd";
            if (!isAdmin)
            {
                branchCode = branch;
            }

            // Awal dibuka (belum ada pilihan) → pakai cabang dari session.
            // Pilihan "All" = semua cabang.
            // Selain itu, pakai cabang yang dipilih user (jangan ditimpa).
            if (string.IsNullOrWhiteSpace(branchCode))
            {
                branchCode = branch;
            }
            else if (branchCode == "All")
            {
                branchCode = "";
            }

            var branchList = IDS.GeneralTable.Branch.GetBranchForDatasource();
            branchList.Insert(0, new SelectListItem
            {
                Value = "All",
                Text = "Semua"
            });
            if (!isAdmin)
            {
                branchList = branchList
                    .Where(x => x.Value == branch)
                    .ToList();
            }

            // Dropdown menampilkan cabang yang sedang dipakai datanya.
            string selectedBranch = branchCode == ""
                ? "All"
                : branchCode;

            ViewData["SelectListBranchCode"] = new SelectList(
                branchList,
                "Value",
                "Text",
                selectedBranch
            );
            ViewBag.UserMenu = MainMenu;

            DateTime from = dateFrom?.Date
                ?? DateTime.Today.AddDays(-6);

            DateTime to = dateTo?.Date
                ?? DateTime.Today;

            // Validasi rentang tanggal.
            if (from > to)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Tanggal awal tidak boleh melebihi tanggal akhir.");

                from = to;
            }

            // Ambil data dashboard dari class.
            SalesDashboard dashboard =
                SalesDashboard.GetDashboard(
                    from,
                    to,
                    branchCode ?? "");

            // Kirim data ke View.
            return View(dashboard);
        }
    }
}