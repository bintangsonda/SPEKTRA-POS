using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Linq.Dynamic.Core;
using Transaction.Employee;

namespace SPOS.Web.UI.Areas.Employee.Controllers
{
    [Area("Employee")]
    public class TransactionPendingController : IDS.Web.UI.Controllers.MenuController
    {
        private readonly IHttpContextAccessor _contextAccessor;
        private string sUser;
        private string sUserGroup;
        private string sBranchCode;
        private string sHO;
        private readonly IWebHostEnvironment _env;

        public TransactionPendingController(IHttpContextAccessor contextAccessor, IWebHostEnvironment env) : base(contextAccessor)
        {
            _contextAccessor = contextAccessor;
            _env = env;
            sUser = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_ID);
            sUserGroup = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_GROUP_CODE);
            sBranchCode = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_BRANCH_CODE);
            sHO = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_BRANCH_HO_STATUS);
            _env = env;
        }

        public ActionResult Index()
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            IDS.Web.UI.Models.GroupAccessLevel AccessLevel = IDS.Web.UI.Models.GroupAccessLevel.GetFormGroupAccess(Convert.ToString(sUserGroup), this.ControllerContext.RouteData.Values["controller"].ToString());

            if (AccessLevel.CreateAccess == -1 || AccessLevel.EditAccess == -1 || AccessLevel.DeleteAccess == -1)
            {
                return RedirectToAction("Index", "Main", new { Area = "" });
            }

            ViewData["Page.Insert"] = AccessLevel.CreateAccess;
            ViewData["Page.Edit"] = AccessLevel.EditAccess;
            ViewData["Page.Delete"] = AccessLevel.DeleteAccess;
            ViewData["FormAction"] = 1;
            ViewData["BranchList"] = new SelectList(IDS.GeneralTable.Branch.GetBranchForDatasource(), "Value", "Text", sBranchCode.ToString());
            ViewData["GroupCode"] = sUserGroup;
            ViewData["UserID"] = sUser;
            // Proses / delete pending transaction hanya untuk SuperAdmin
            ViewData["CanProcess"] = string.Equals(sUserGroup, "SuAd", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            ViewBag.UserMenu = MainMenu;

            return View();
        }

        public JsonResult GetData(DateTime TransDateFrom, DateTime TransDateTo, string Branch)
        {
            if (sUser == null)
                throw new Exception("Anda tidak memiliki akses ke halaman ini");

            JsonResult result = new JsonResult(new { });

            try
            {
                var draw = Request.Form["draw"].FirstOrDefault();
                var start = Request.Form["start"].FirstOrDefault();
                var length = Request.Form["length"].FirstOrDefault();
                var orderColumnIndex = Request.Form["order[0][column]"].FirstOrDefault();
                var sortColumn = Request.Form[$"columns[{orderColumnIndex}][name]"].FirstOrDefault();
                var sortColumnDir = Request.Form["order[0][dir]"].FirstOrDefault();
                var searchValue = Request.Form["search[value]"].FirstOrDefault();

                int pageSize = length != null ? Convert.ToInt32(length) : 0;
                int skip = start != null ? Convert.ToInt32(start) : 0;
                int totalRecords = 0;
                int totalRecordsShowing = 0;

                TransDateTo = TransDateTo.Date.AddHours(23).AddMinutes(59).AddSeconds(59);
                Branch = string.IsNullOrEmpty(Branch) ? null : Branch;

                List<CashierH> datalist = CashierH.GetPending(TransDateFrom, TransDateTo, Branch) ?? new List<CashierH>();

                totalRecords = datalist.Count;

                // Sorting
                if (!(string.IsNullOrEmpty(sortColumn) && string.IsNullOrEmpty(sortColumnDir)))
                {
                    datalist = datalist.AsQueryable().OrderBy(sortColumn + " " + sortColumnDir).ToList();
                }

                // Search
                if (!string.IsNullOrEmpty(searchValue))
                {
                    string searchValueLower = searchValue.ToLower();

                    datalist = datalist.Where(x =>
                                             (x.TransCode ?? "").ToLower().Contains(searchValueLower) ||
                                             (x.BranchCode ?? "").ToLower().Contains(searchValueLower) ||
                                             (x.CustID ?? "").ToLower().Contains(searchValueLower) ||
                                             (x.OperatorID ?? "").ToLower().Contains(searchValueLower) ||
                                             (x.TransRemark ?? "").ToLower().Contains(searchValueLower) ||
                                             x.TransTotalAmt.ToString().Contains(searchValueLower) ||
                                             x.TransDate.ToString(IDS.Tool.GlobalVariable.DEFAULT_DATETIME_FORMAT).ToLower().Contains(searchValueLower)
                                             ).ToList();
                }

                totalRecordsShowing = datalist.Count();

                // Paging
                if (pageSize > 0)
                    datalist = datalist.Skip(skip).Take(pageSize).ToList();

                result = this.Json(new { draw = draw, recordsFiltered = totalRecordsShowing, recordsTotal = totalRecords, data = datalist });
            }
            catch
            {
                throw;
            }

            return result;
        }

        public JsonResult Detail(string TransCode)
        {
            if (sUser == null)
                return Json(new { success = 0, msg = "Sesi berakhir, silakan login kembali." });

            CashierH data = CashierH.GetDataBill(TransCode);
            return Json(data);
        }

        [HttpPost]
        public JsonResult Process(string TransCode, string ProcessDate)
        {
            if (sUser == null)
                return Json(new { success = 0, msg = "Sesi berakhir, silakan login kembali." });

            if (!string.Equals(sUserGroup, "SuAd", StringComparison.OrdinalIgnoreCase))
                return Json(new { success = 0, msg = "Anda tidak memiliki akses untuk memproses transaksi." });

            DateTime processDate;
            if (!DateTime.TryParseExact(ProcessDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out processDate))
                return Json(new { success = 0, msg = "Tanggal proses tidak valid." });

            try
            {
                CashierH data = CashierH.GetDataBill(TransCode);
                if (data == null || string.IsNullOrEmpty(data.TransCode) || data.Details == null || data.Details.Count == 0)
                    return Json(new { success = 0, msg = "Transaksi tidak ditemukan." });

                int result = CashierH.ProcessPending(TransCode, processDate);
                if (result <= 0)
                    return Json(new { success = 0, msg = "Transaksi tidak ditemukan atau sudah diproses." });

                string stockWarning = "";
                for (int i = 0; i < data.Details.Count; i++)
                {
                    int resultStockBalance = SPOS.Inventory.Stock.StockBalance.AddQtyOut(
                        data.Details[i].ProductCode,
                        data.Details[i].Qty,
                        data.BranchCode,
                        data.Details[i].SalesType);

                    if (resultStockBalance < 1)
                        stockWarning = " Transaksi diproses, tetapi gagal memperbarui stok untuk " + data.Details[i].ProductName + ".";
                }

                if (!string.IsNullOrEmpty(stockWarning))
                    return Json(new { success = 1, warning = 1, msg = stockWarning.Trim() });

                return Json(new { success = 1, warning = 0, msg = "Transaksi berhasil diproses." });
            }
            catch (Exception ex)
            {
                return Json(new { success = 0, msg = ex.Message });
            }
        }

        [HttpPost]
        public JsonResult Delete(string TransCode)
        {
            if (sUser == null)
                return Json(new { success = 0, msg = "Sesi berakhir, silakan login kembali." });

            if (!string.Equals(sUserGroup, "SuAd", StringComparison.OrdinalIgnoreCase))
                return Json(new { success = 0, msg = "Anda tidak memiliki akses untuk menghapus transaksi." });

            try
            {
                int result = CashierH.CancelPending(TransCode);
                if (result > 0)
                    return Json(new { success = 1, msg = "Transaksi tertunda dibatalkan. Stok tidak diperbarui." });

                return Json(new { success = 0, msg = "Transaksi tidak ditemukan atau sudah diproses." });
            }
            catch (Exception ex)
            {
                return Json(new { success = 0, msg = ex.Message });
            }
        }
    }
}
