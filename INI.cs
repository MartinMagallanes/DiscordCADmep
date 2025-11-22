using Autodesk.AutoCAD.GraphicsSystem;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Fabrication;
using Autodesk.Fabrication.Content;
using Autodesk.Fabrication.DB;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Security.Permissions;
using System.Windows.Forms;
using CADapp = Autodesk.AutoCAD.ApplicationServices.Application;
using FabApp = Autodesk.Fabrication.ApplicationServices.Application;
using FabDB = Autodesk.Fabrication.DB.Database;

namespace DiscordCADmep
{
    public class INI : IExtensionApplication
    {
        public static string AcadYear { get; private set; }
        void IExtensionApplication.Initialize()
        {
            var acadpath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            AcadYear = new String(acadpath.ToCharArray().Where(p => char.IsDigit(p) == true).ToArray());
            try
            {
                Assembly.LoadFrom($@"C:\Program Files\Autodesk\Fabrication {AcadYear}\CADmep\FabricationAPI.dll");
            }
            catch { }
            CADapp.DocumentManager.MdiActiveDocument.Editor.WriteMessage("\nLoaded DiscordCADmep!");
        }

        void IExtensionApplication.Terminate() { }
    }

    public class Commands
    {
        [CommandMethod("ExportItemData")]
        public static void ExportItemData()
        {
            string configFolder = Path.GetFullPath(Path.GetDirectoryName(FabApp.WorkingDirectory));
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

            string itemReportPath = Path.Combine(configFolder, $"ItemReport_{timestamp}.csv");

            var itemsCsv = new List<string> { "ServiceName,ServiceTemplate,ButtonName,ItemFilePath,ProductListEntryName,ConditionDescription,GreaterThan,Id,LessThanEqualTo" };

            foreach (var service in FabDB.Services)
            {
                var serviceName = service.Name;
                var serviceTemplate = service.ServiceTemplate;
                if (serviceTemplate == null)
                    continue;
                string templateName = serviceTemplate.Name;
                var serviceTabs = serviceTemplate.ServiceTabs;
                if (serviceTabs != null)
                {
                    foreach (var tab in serviceTabs)
                    {
                        var buttons = tab.ServiceButtons;
                        if (buttons != null)
                        {
                            foreach (var button in buttons)
                            {
                                string buttonName = button.Name;

                                var sbItems = button.ServiceButtonItems;
                                if (sbItems != null)
                                {
                                    foreach (var sbItem in sbItems)
                                    {
                                        Item item = null;
                                        try
                                        {
                                            item = ContentManager.LoadItem(sbItem.ItemPath);
                                        }
                                        catch { }
                                        string itemPath = item != null ? item.FilePath : "";

                                        if (item != null && item.ProductList != null && item.ProductList.Rows != null)
                                        {
                                            var condition = sbItem.ServiceTemplateCondition;
                                            string conditionDesc = condition != null ? condition.Description : "";
                                            string greaterThan = condition != null ?
                                                (condition.GreaterThan > -1 ?
                                                    condition.GreaterThan.ToString() :
                                                    "Unrestricted") :
                                                "N/A";
                                            string id = condition != null ? condition.Id.ToString() : "N/A";
                                            string lessThanEqualTo = condition != null ?
                                                (condition.LessThanEqualTo > -1 ?
                                                    condition.LessThanEqualTo.ToString() :
                                                    "Unrestricted") :
                                                "N/A";
                                            foreach (var plRow in item.ProductList.Rows)
                                            {
                                                string entryName = "";
                                                try
                                                {
                                                    entryName = plRow.Name;
                                                }
                                                catch { }
                                                itemsCsv.Add($"{serviceName.WrapForCSV()},{templateName.WrapForCSV()},{buttonName.WrapForCSV()},{itemPath.WrapForCSV()},{entryName.WrapForCSV()},{conditionDesc.WrapForCSV()},{greaterThan.WrapForCSV()},{id.WrapForCSV()},{lessThanEqualTo.WrapForCSV()}");
                                            }
                                        }
                                        else
                                        {
                                            itemsCsv.Add($"{serviceName.WrapForCSV()},{templateName.WrapForCSV()},{buttonName.WrapForCSV()},{itemPath.WrapForCSV()},N/A,N/A,N/A,N/A,N/A");
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            File.WriteAllLines(itemReportPath, itemsCsv);
            Process.Start("explorer.exe", itemReportPath);
            Popup($"Item data exported to {itemReportPath}");
        }

        [CommandMethod("GetPriceTables")]
        public static void GetPriceTables()
        {
            string configFolder = Path.GetFullPath(Path.GetDirectoryName(FabApp.WorkingDirectory));
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select output folder for Price Tables";
                dialog.ShowNewFolderButton = true;
                dialog.SelectedPath = configFolder;
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    configFolder = dialog.SelectedPath;
                }
                else
                {
                    Popup("Export cancelled: No folder selected.");
                    return;
                }
            }

            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            configFolder = Path.Combine(configFolder, $"PriceTables_{timestamp}");
            Directory.CreateDirectory(configFolder);
            string priceListReportPath = Path.Combine(configFolder, $"PriceLists.csv");

            var priceListCsv = new List<string> { "SupplierGroup,PriceListName,Id,Cost,Discount,Units,Date,Status" };
            var priceBreakPointCsv = new Dictionary<string, List<string>>();

            foreach (var group in FabDB.SupplierGroups)
            {
                var groupName = group.Name;
                foreach (var list in group.PriceLists)
                {
                    var listName = list.Name;
                    if (list is PriceList priceList)
                    {
                        foreach (var entry in priceList.Products)
                        {
                            var id = entry.DatabaseId;
                            var costedByLength = entry.CostedByLength;
                            var date = entry.Date.HasValue ? entry.Date.Value.ToString("dd/MM/yyyy") : "None";
                            var discountCode = entry.DiscountCode;
                            var status = entry.Status;
                            var value = entry.Value;
                            priceListCsv.Add(StringExtensions.WrapForCSV(groupName, listName, id, value, discountCode, costedByLength ? "per(ft)" : "(each)", date, status));
                        }
                    }
                    else if (list is PriceListWithBreakPoints bpList)
                    {
                        var table = bpList.DefaultTable;
                        priceBreakPointCsv.Add(listName, new List<string>());

                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("SupplierGroup", groupName));
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("PriceListName", listName));
                        var costedBy = bpList.CostedBy;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("CostedBy", costedBy));
                        var horizontalUnits = bpList.HorizonatalUnits;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("HorizontalUnits", horizontalUnits));
                        var horizontalBreakPointType = bpList.HorizontalBreakPointType;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("HorizontalBreakPointType", horizontalBreakPointType));
                        var horizontalCompareBy = bpList.HorizontalCompareBy;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("HorizontalCompareBy", horizontalCompareBy));
                        var verticalBreakPointType = bpList.VerticalBreakPointType;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("VerticalBreakPointType", verticalBreakPointType));
                        var verticalCompareBy = bpList.VerticalCompareBy;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("VerticalCompareBy", verticalCompareBy));
                        var verticalUnits = bpList.VerticalUnits;
                        priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV("VerticalUnits", verticalUnits));

                        foreach (var row in table.VerticalBreakPoints.OrderBy(v => v))
                        {
                            var rowValues = new List<string> { row.ToString() };
                            foreach (var col in table.HorizontalBreakPoints.OrderBy(h => h))
                            {
                                rowValues.Add(col.ToString());
                            }
                            priceBreakPointCsv[listName].Add(StringExtensions.WrapForCSV(rowValues));
                        }
                    }
                }
                var discountType = group.Discounts.Type;
                foreach (var discount in group.Discounts.Discounts)
                {
                    var code = discount.Code;
                    var description = discount.Description;
                    var value = discount.Value;
                }
            }

            File.WriteAllLines(priceListReportPath, priceListCsv);
            foreach (var kvp in priceBreakPointCsv)
            {
                var priceBpPath = Path.Combine(configFolder, $"PriceBreakPoints_{kvp.Key}.csv");
                File.WriteAllLines(priceBpPath, kvp.Value);
            }
            var result = MessageBox.Show(
                "Price Tables exported.\n\nOpen export folder now?",
                "Export Complete",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            );
            if (result == DialogResult.Yes)
            {
                Process.Start("explorer.exe", configFolder);
            }
        }

        [CommandMethod("GetProductInfo")]
        public static void GetProductInfo()
        {
            string configFolder = Path.GetFullPath(Path.GetDirectoryName(FabApp.WorkingDirectory));
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select output folder for Product Info";
                dialog.ShowNewFolderButton = true;
                dialog.SelectedPath = configFolder;
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    configFolder = dialog.SelectedPath;
                }
                else
                {
                    Popup("Export cancelled: No folder selected.");
                    return;
                }
            }
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string productReportPath = Path.Combine(configFolder, $"ProductInfo_{timestamp}.csv");

            var header = new List<string> { "Id", "Group", "Manufacturer", "ProductName", "Description", "Size", "Material", "Specification", "InstallType", "Source", "Range", "Finish", "(skip)", "Id" }; //14 columns
            var prodDefs = new Dictionary<string, string>();
            foreach (var productDef in ProductDatabase.ProductDefinitions)
            {
                var id = productDef.Id;

                var group = productDef.Group;
                var manufacturer = productDef.Manufacturer;
                var product = productDef.ProductName;
                var description = productDef.Description;
                var size = productDef.Size;
                var material = productDef.Material;
                var spec = productDef.Specification;
                var installType = productDef.InstallType;
                var sourceDescription = productDef.Source;
                var range = productDef.Range;
                var finish = productDef.Finish;
                var externalIds = new List<string>();
                foreach (var supplierIdDef in productDef.SupplierIds)
                {
                    string supplierName = supplierIdDef.ProductSupplier?.Name ?? "N/A";
                    string externalId = supplierIdDef.Id ?? "N/A";
                    externalIds.Add(externalId);
                    if (!header.Contains(supplierName))
                    {
                        header.Add(supplierName);
                    }
                }
                var part1 = StringExtensions.WrapForCSV(id, group, manufacturer, product, description, size, material, spec, installType, sourceDescription, range, finish, "N/A", id);
                var part2 = StringExtensions.WrapForCSV(externalIds);
                prodDefs[id] = $"{part1},{part2},";
            }
            var prodDefColumns = header.Count;

            header.AddRange(new List<string> { "(skip)", "(ignore)SupplierGroup", "(ignore)PriceListName", "Id", "Cost", "Discount", "Units", "Date DD/MM/YYYY", "Status" });
            var priceLists = new Dictionary<string, List<string>>();
            foreach (var supplierGroup in FabDB.SupplierGroups)
            {
                var groupName = supplierGroup.Name;
                foreach (var list in supplierGroup.PriceLists)
                {
                    if (list is PriceList priceList)
                    {
                        var listName = priceList.Name;
                        foreach (var entry in priceList.Products)
                        {
                            var id = entry.DatabaseId;
                            var value = entry.Value;
                            var discountCode = entry.DiscountCode;
                            var costedByLength = entry.CostedByLength; //Units
                            var date = entry.Date.HasValue ? entry.Date.Value.ToString("dd/MM/yyyy") : "None";
                            var status =
                                entry.Status == ProductEntryStatus.Active ? "Active" :
                                entry.Status == ProductEntryStatus.PriceOnApplication ? "POA" :
                                "Discon";
                            var part3 = StringExtensions.WrapForCSV("N/A", groupName, listName, id, value, discountCode, costedByLength ? "per(ft)" : "(each)", date, status);

                            if (!priceLists.ContainsKey(id))
                            {
                                priceLists.Add(id, new List<string>());
                            }

                            priceLists[id].Add(part3);
                        }
                    }
                }
            }
            var skipProdDefColumns = string.Empty;
            for (int i = 0; i < prodDefColumns; i++)
            {
                skipProdDefColumns += "N/A,";
            }

            var skipPriceListColumns = string.Empty;
            for (int i = 0; i < 9; i++)
            {
                skipPriceListColumns += "N/A,";
            }

            var productCSV = new List<string>() { StringExtensions.WrapForCSV(header) };
            foreach (var kvp in prodDefs)
            {
                var id = kvp.Key;
                var line = kvp.Value;
                if (priceLists.TryGetValue(id, out var priceListEntries))
                {
                    foreach (var priceListEntry in priceListEntries)
                    {
                        productCSV.Add($"{line}{priceListEntry}");
                    }
                }
                else
                {
                    productCSV.Add($"{line}{skipPriceListColumns}");
                }
            }
            foreach (var kvp in priceLists)
            {
                var id = kvp.Key;
                if (!prodDefs.ContainsKey(id))
                {
                    foreach (var priceListEntry in priceLists[id])
                    {
                        productCSV.Add($"{skipProdDefColumns}{priceListEntry}");
                    }
                }
            }

            File.WriteAllLines(productReportPath, productCSV);
            Process.Start("explorer.exe", productReportPath);
            Popup($"Product Info exported to {productReportPath}");
        }

        public static void Popup(object str)
        {
            CADapp.ShowAlertDialog(str.ToString());
            Princ(str.ToString());
        }
        public static void Princ(object str)
        {
            CADapp.DocumentManager.MdiActiveDocument.Editor.WriteMessage("\n");
            if (str != null)
            {
                CADapp.DocumentManager.MdiActiveDocument.Editor.WriteMessage(str.ToString());
            }
        }
    }
    public static class StringExtensions
    {
        public static string WrapForCSV(this string value)
        {
            string s = value ?? "N/A";
            return $"\" {s.Replace("\"", "''")}\"";
        }
        public static string WrapForCSV(params object[] values)
        {
            if (values == null || values.Length == 0)
                return "N/A";

            var wrappedValues = values.Select(v => v == null ? "N/A".WrapForCSV() : v?.ToString().WrapForCSV());
            return string.Join(",", wrappedValues);
        }
        public static string WrapForCSV(this IEnumerable<string> values)
        {
            if (values == null || !values.Any())
                return "N/A";
            var wrappedValues = values.Select(v => v == null ? "N/A".WrapForCSV() : v?.ToString().WrapForCSV());
            return string.Join(",", wrappedValues);
        }
    }
}