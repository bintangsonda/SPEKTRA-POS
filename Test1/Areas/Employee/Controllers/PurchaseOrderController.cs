using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Linq.Dynamic.Core;
using Transaction.Employee;

namespace SPOS.Web.UI.Areas.Employee.Controllers
{
    [Area("Employee")]
    public class PurchaseOrderController : IDS.Web.UI.Controllers.MenuController
    {
        private readonly IHttpContextAccessor _contextAccessor;
        private string sUser;
        private string sUserGroup;
        private string sBranchCode;
        private string sHO;
        private readonly IWebHostEnvironment _env;

        public PurchaseOrderController(IHttpContextAccessor contextAccessor, IWebHostEnvironment env) : base(contextAccessor)
        {
            _contextAccessor = contextAccessor;
            _env = env;
            sUser = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_ID);
            sUserGroup = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_GROUP_CODE);
            sBranchCode = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_BRANCH_CODE);
            sHO = _contextAccessor?.HttpContext?.Session.GetString(IDS.Tool.GlobalVariable.SESSION_USER_BRANCH_HO_STATUS);
            _env = env;
        }

        public JsonResult GetData(string Branch,string DateFrom,string DateTo)
        {
            if (sUser == null)
                throw new Exception("Anda tidak memiliki akses untuk membuka halaman ini");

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
                int totalRecords = 0; // Total keseluruhan data
                int totalRecordsShowing = 0; // Total data setelah filter / search

                DateTime DtFrom = Convert.ToDateTime(DateFrom);
                DateTime DtTo = Convert.ToDateTime(DateTo);
                List<PurchaseOrderH> datalist = PurchaseOrderH.GetData(Branch, DtFrom, DtTo);
                if (datalist != null)
                {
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

                        datalist = datalist.Where(x => x.POHNo.ToLower().Contains(searchValueLower) ||
                                                 x.POHDate.ToString(IDS.Tool.GlobalVariable.DEFAULT_DATETIME_FORMAT).ToLower().Contains(searchValueLower) ||
                                                 x.BranchCode.ToString().ToLower().Contains(searchValueLower) ||
                                                 x.Supplier.ToString().ToLower().Contains(searchValueLower) ||
                                                 x.TotalAmt.ToString().Contains(searchValueLower) ||
                                                 x.CreatedBy.ToString().ToLower().Contains(searchValueLower) ||
                                                 x.LastUpdate.ToString(IDS.Tool.GlobalVariable.DEFAULT_DATETIME_FORMAT).ToLower().Contains(searchValueLower)
                                                 ).ToList();
                    }

                    totalRecordsShowing = datalist.Count();

                    // Paging
                    if (pageSize > 0)
                        datalist = datalist.Skip(skip).Take(pageSize).ToList();

                    // Returning Json Data
                    result = this.Json(new { draw = draw, recordsFiltered = totalRecordsShowing, recordsTotal = totalRecords, data = datalist });
                }
            }
            catch
            {
                throw;
            }

            return result;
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

            var branchCode = sBranchCode;

            var branchList = IDS.GeneralTable.Branch.GetBranchForDatasource();

            if (sUserGroup != "SuAd")
            {
                branchList = branchList
                    .Where(x => x.Value == branchCode)
                    .ToList();
            }

            ViewData["BranchList"] = new SelectList(
                branchList,
                "Value",
                "Text",
                branchCode
            );
            ViewBag.UserMenu = MainMenu;

            return View();
        }

        public JsonResult GetProductListForPO(string Branch)
        {
            if (string.IsNullOrEmpty(Branch))
            {
                Branch = sBranchCode;
            }
            var products = General.Catalog.Product.GetProductListForPO(Branch);

            return Json(products);
        }

        [HttpGet]
        public ActionResult Create(string POHNo)
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            IDS.Web.UI.Models.GroupAccessLevel AccessLevel = IDS.Web.UI.Models.GroupAccessLevel.GetFormGroupAccess(Convert.ToString(sUserGroup), this.ControllerContext.RouteData.Values["controller"].ToString());

            if (AccessLevel.ReadAccess == -1 ||
                (string.IsNullOrEmpty(POHNo) && AccessLevel.CreateAccess == 0) ||
                (!string.IsNullOrEmpty(POHNo) && AccessLevel.EditAccess == 0))
            {
                return RedirectToAction("error403", "error", new { area = "" });
            }

            ViewData["Page.Insert"] = AccessLevel.CreateAccess;
            ViewData["Page.Edit"] = AccessLevel.EditAccess;
            ViewData["Page.Delete"] = AccessLevel.DeleteAccess;

            PurchaseOrderH model;

            if (string.IsNullOrEmpty(POHNo))
            {
                // Mode Add
                ViewData["FormAction"] = 1;
                model = new PurchaseOrderH();
                model.POHDate = DateTime.Now;
                model.Status = 0;
                model.BranchCode = sBranchCode;
                model.PODetail = new List<PurchaseOrderD>();
            }
            else
            {
                // Mode Edit
                ViewData["FormAction"] = 2;
                model = PurchaseOrderH.GetDataByPOHNo(POHNo);
                if (model == null)
                    return RedirectToAction("Index", "PurchaseOrder", new { Area = "Employee" });
            }

            var branchCode = sBranchCode;

            var branchList = IDS.GeneralTable.Branch.GetBranchForDatasource();

            if (sUserGroup != "SuAd")
            {
                branchList = branchList
                    .Where(x => x.Value == branchCode)
                    .ToList();
            }

            ViewData["BranchList"] = new SelectList(
                branchList,
                "Value",
                "Text",
                branchCode
            );
            ViewData["ProdCodeList"] = new SelectList(General.Catalog.Product.GetProductListForPO(string.IsNullOrEmpty(model.BranchCode) ? sBranchCode : model.BranchCode), "Value", "Text");

            ViewBag.UserMenu = MainMenu;

            return View(model);
        }

        [HttpPost]
        public ActionResult Create(int? FormAction, Transaction.Employee.PurchaseOrderH dataModal)
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            IDS.Web.UI.Models.GroupAccessLevel AccessLevel = IDS.Web.UI.Models.GroupAccessLevel.GetFormGroupAccess(Convert.ToString(sUserGroup), this.ControllerContext.RouteData.Values["controller"].ToString());

            if (AccessLevel.ReadAccess == -1 || AccessLevel.CreateAccess == 0)
            {
                return RedirectToAction("error403", "error", new { area = "" });
            }

            ViewData["Page.Insert"] = AccessLevel.CreateAccess;
            ViewData["Page.Edit"] = AccessLevel.EditAccess;
            ViewData["Page.Delete"] = AccessLevel.DeleteAccess;

            ModelState.Clear();
            if (ModelState.IsValid)
            {
                string currentUser = sUser as string;

                if (string.IsNullOrWhiteSpace(currentUser))
                {
                    return Json("SessionTimeOut");
                }
                try
                {
                    dataModal.CreatedBy = currentUser;
                    dataModal.LastUpdateBy = currentUser;

                    if (dataModal.PODetail == null || dataModal.PODetail.Count == 0)
                    {
                        return Json(new { msg = "Pesanan Pembelian harus memiliki minimal 1 detail item!", success = 0 });
                    }

                    int result = dataModal.InsUpDel((int)FormAction);

                    if (result > 0)
                    {
                        if ((int)FormAction == 1)
                        {
                            return Json(new { msg = "Pesanan Pembelian baru berhasil disimpan. No. PO: " + dataModal.POHNo, success = 1, sno = dataModal.POHNo });
                        }
                        else
                        {
                            return Json(new { msg = "Pesanan Pembelian berhasil diubah.", success = 1, sno = dataModal.POHNo });
                        }
                    }
                    else
                        throw new Exception("Error");
                }
                catch (Exception ex)
                {
                    return Json(new { msg = ex.Message, success = 0 });
                }
            }
            else
            {
                return Json(new { msg = "Gagal! Mode tidak valid!", success = 0 });
            }
        }

        public ActionResult Delete(PurchaseOrderH DataModal)
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            IDS.Web.UI.Models.GroupAccessLevel AccessLevel = IDS.Web.UI.Models.GroupAccessLevel.GetFormGroupAccess(Convert.ToString(sUserGroup), this.ControllerContext.RouteData.Values["controller"].ToString());

            if (AccessLevel.ReadAccess == -1 || AccessLevel.CreateAccess == 0)
            {
                return RedirectToAction("error403", "error", new { area = "" });
            }

            ViewData["Page.Insert"] = AccessLevel.CreateAccess;
            ViewData["Page.Edit"] = AccessLevel.EditAccess;
            ViewData["Page.Delete"] = AccessLevel.DeleteAccess;

            ModelState.Clear();
            if (DataModal != null)
            {
                if (ModelState.IsValid)
                {
                    string currentUser = sUser as string;

                    if (string.IsNullOrWhiteSpace(currentUser))
                    {
                        return Json("SessionTimeOut");
                    }

                    try
                    {
                        DataModal.LastUpdateBy = currentUser;
                        DataModal.Supplier = "Empty";
                        DataModal.BranchCode = "";
                        DataModal.Remark = "";

                        int result = DataModal.InsUpDel(3);
                        if (result < 1)
                        {
                            return Json(new { msg = "Gagal menghapus Pesanan Pembelian No : " + DataModal.POHNo, success = 0 });
                        }
                        return Json(new { msg = "Data berhasil dihapus", success = 1, sno = DataModal.POHNo });
                    }
                    catch (Exception ex)
                    {
                        return Json(new { msg = ex.Message, success = 0 });
                    }
                }
                else
                {
                    return Json(new { msg = "Gagal! Mode tidak valid!", success = 0 });
                }
            }
            else
            {
                return Json(new { msg = "Gagal! Mode tidak valid!" });
            }
        }

        public ActionResult Proses(PurchaseOrderH DataModal)
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            IDS.Web.UI.Models.GroupAccessLevel AccessLevel = IDS.Web.UI.Models.GroupAccessLevel.GetFormGroupAccess(Convert.ToString(sUserGroup), this.ControllerContext.RouteData.Values["controller"].ToString());

            if (AccessLevel.ReadAccess == -1 || AccessLevel.EditAccess == 0)
            {
                return RedirectToAction("error403", "error", new { area = "" });
            }

            ModelState.Clear();
            if (DataModal != null)
            {
                string currentUser = sUser as string;

                if (string.IsNullOrWhiteSpace(currentUser))
                {
                    return Json("SessionTimeOut");
                }

                try
                {
                    // Ambil data PO dari DB agar POHDate asli terbaca (JS hanya mengirim POHNo)
                    PurchaseOrderH data = PurchaseOrderH.GetDataByPOHNo(DataModal.POHNo);
                    if (data == null)
                    {
                        return Json(new { msg = "Pesanan Pembelian No : " + DataModal.POHNo + " tidak ditemukan", success = 0 });
                    }

                    data.LastUpdateBy = currentUser;

                    int result = data.Proses();
                    if (result < 1)
                    {
                        return Json(new { msg = "Gagal memproses Pesanan Pembelian No : " + data.POHNo, success = 0 });
                    }
                    return Json(new { msg = "Pesanan Pembelian No : " + data.POHNo + " telah diproses. Stok telah diperbarui.", success = 1, sno = data.POHNo });
                }
                catch (Exception ex)
                {
                    return Json(new { msg = ex.Message, success = 0 });
                }
            }
            else
            {
                return Json(new { msg = "Gagal! Mode tidak valid!" });
            }
        }

        public ActionResult CancelProses(PurchaseOrderH DataModal)
        {
            if (sUser == null)
                return RedirectToAction("index", "Main", new { area = "" });

            IDS.Web.UI.Models.GroupAccessLevel AccessLevel = IDS.Web.UI.Models.GroupAccessLevel.GetFormGroupAccess(Convert.ToString(sUserGroup), this.ControllerContext.RouteData.Values["controller"].ToString());

            if (AccessLevel.ReadAccess == -1 || AccessLevel.EditAccess == 0)
            {
                return RedirectToAction("error403", "error", new { area = "" });
            }

            ModelState.Clear();
            if (DataModal != null)
            {
                string currentUser = sUser as string;

                if (string.IsNullOrWhiteSpace(currentUser))
                {
                    return Json("SessionTimeOut");
                }

                try
                {
                    // Ambil data PO dari DB agar POHDate asli terbaca (JS hanya mengirim POHNo)
                    PurchaseOrderH data = PurchaseOrderH.GetDataByPOHNo(DataModal.POHNo);
                    if (data == null)
                    {
                        return Json(new { msg = "Pesanan Pembelian No : " + DataModal.POHNo + " tidak ditemukan", success = 0 });
                    }

                    data.LastUpdateBy = currentUser;

                    int result = data.CancelProses();
                    if (result < 1)
                    {
                        return Json(new { msg = "Gagal membatalkan Pesanan Pembelian No : " + data.POHNo, success = 0 });
                    }
                    return Json(new { msg = "Pesanan Pembelian No : " + data.POHNo + " telah dibatalkan. Stok telah dikembalikan.", success = 1, sno = data.POHNo });
                }
                catch (Exception ex)
                {
                    return Json(new { msg = ex.Message, success = 0 });
                }
            }
            else
            {
                return Json(new { msg = "Gagal! Mode tidak valid!" });
            }
        }

        [HttpGet]
        public ActionResult Edit(string POHNo)
        {
            // Render halaman Create dalam mode Edit (form terisi data PO).
            // Semua logika (cek akses, load data, BranchList, ProdCodeList) ada di Create(POHNo).
            return Create(POHNo);
        }

    }
}
