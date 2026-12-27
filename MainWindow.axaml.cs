using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Styling;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Threading;
using System.Collections.Generic;
using System.Linq;
using System;

namespace FinancialApplication;

public partial class MainWindow : Window
{
    private decimal totalNumber = 0;
    private string transactionName;
    private bool isExpense = true;
    private bool isReady = false;
    private int selectedPeriod = 1;
    private AppSettings settings = AppSettings.Load();

    // Set while the box is being used to edit, and while the delete box is open
    private Transaction? editingTransaction;
    private Transaction? transactionToDelete;
    private Invoice? editingInvoice;
    private Invoice? invoiceToDelete;

    private readonly string[] expenseCategories = { "Software", "Meals", "Travel", "Office", "Marketing", "Other" };
    private readonly string[] incomeCategories = { "Client payment", "Sales", "Other" };
    private readonly string[] periodNames = { "the last 3 months", "the last 6 months", "the last 12 months", "this year" };

    // The graph is drawn on a 600 x 200 area, this keeps all the lines the same size
    private const string pathBounds = "M0,0 L0,0 M600,200 L600,200 ";

    private record Totals(decimal income, decimal expenses, decimal balance, int months);
    private record ChartData(DateTime firstMonth, int count, decimal[] income, decimal[] expenses);

    public ObservableCollection<NotificationViewModel> Notifications { get; } = new();

    // What the list on the Transactions tab shows (filtered by the selected period)
    public ObservableCollection<Transaction> Transactions { get; } = new();

    // The latest few transactions for the Overview tab
    public ObservableCollection<Transaction> RecentTransactions { get; } = new();

    // The invoice cards on the Invoices tab (the ones that are paid inside the selected period + all unpaid)
    public ObservableCollection<Invoice> Invoices { get; } = new();

    // List<Transaction> transactions = new List<Transaction>(); (<- This is gonna rewrite the whole list every start NOT GOOD)

    // Every transaction, the lists above are made from this one
    // It gets saved to a file (TransactionStore) every time something changes
    private List<Transaction> allTransactions = new List<Transaction>();

    // Every invoice, saved to its own file (InvoiceStore)
    // A paid invoice also has a matching transaction (same invoiceNumber) so it counts as income everywhere
    private List<Invoice> allInvoices = new List<Invoice>();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;

        // Load the saved transactions, the first launch has none so it gets the sample rows
        var savedTransactions = TransactionStore.Load();
        if (savedTransactions != null)
        {
            allTransactions = savedTransactions;
        }
        else
        {
            // Sample rows so the app isn't empty on launch, purely for show, remove once you don't want them anymore
            var sampleTransactions = new (string name, string category, decimal amount, int daysAgo)[]
            {
                ("Acme Studio", "Client payment", 4250m, 3),
                ("Notion Labs", "Software", -24m, 4),
                ("Juniper Coffee", "Meals", -18.50m, 5),
                ("Bluepine Co.", "Client payment", 2800m, 8),
                ("Pixel Tools", "Software", -15m, 10),
                ("Cowork Space", "Office", -450m, 24),
                ("Fieldwork Agency", "Client payment", 3600m, 33),
                ("AdLoop", "Marketing", -600m, 52),
                ("Morrow Goods", "Client payment", 1950m, 71),
                ("SkyJet", "Travel", -412m, 95),
                ("Acme Studio", "Client payment", 3900m, 118),
                ("Paper Plus", "Office", -86.40m, 140)
            };
            foreach (var sample in sampleTransactions)
            {
                allTransactions.Add(new Transaction
                {
                    transactionName = sample.name,
                    transactionCategory = sample.category,
                    transactionAmount = sample.amount,
                    date = DateTime.Today.AddDays(-sample.daysAgo)
                });
            }
            SaveTransactions();
        }

        // Load the saved invoices, the first launch has none so it gets the sample ones
        var savedInvoices = InvoiceStore.Load();
        if (savedInvoices != null)
        {
            allInvoices = savedInvoices;
        }
        else
        {
            allInvoices.Add(new Invoice { number = "INV-021", client = "Morrow Goods", amount = 1950m, dueDate = DateTime.Today.AddDays(-12) });
            allInvoices.Add(new Invoice { number = "INV-022", client = "Fieldwork Agency", amount = 3600m, dueDate = DateTime.Today.AddDays(9) });
            allInvoices.Add(new Invoice { number = "INV-023", client = "Bluepine Co.", amount = 2800m, dueDate = DateTime.Today.AddDays(-8), isPaid = true, paidDate = DateTime.Today.AddDays(-8) });
            allInvoices.Add(new Invoice { number = "INV-024", client = "Acme Studio", amount = 4250m, dueDate = DateTime.Today.AddDays(-3), isPaid = true, paidDate = DateTime.Today.AddDays(-3) });

            // The paid sample ones use the matching sample transaction if there is one
            foreach (var invoice in allInvoices.Where(i => i.isPaid))
            {
                var payment = allTransactions.FirstOrDefault(t => t.invoiceNumber == "" && t.isIncome && t.transactionName == invoice.client && t.transactionAmount == invoice.amount);
                if (payment != null)
                {
                    payment.invoiceNumber = invoice.number;
                }
                else
                {
                    AddInvoicePayment(invoice);
                }
            }

            SaveTransactions();
            SaveInvoices();
        }

        // The "···" and "Mark as paid" buttons in the lists are handled here (buttons inside list templates)
        AddHandler(Button.ClickEvent, ListButtonClicked);

        // Settings
        CompanyNameBox.Text = settings.companyName;
        DarkModeSwitch.IsChecked = settings.darkMode;
        ApplyTheme(settings.darkMode);
        UpdateCompanyName();
        UpdateExportFolderText();

        TransactionDateBox.DisplayDateEnd = DateTime.Today;
        SetTransactionType(true);
        isReady = true;
        RefreshAll();
    }

    // Notification methods
    private void ShowNotification(string message)
    {
        var notification = new NotificationViewModel(
            message,
            n => Notifications.Remove(n)
        );

        Notifications.Add(notification);
        
        // Removes notification after 3 seconds
        _ = Task.Delay(3000).ContinueWith(_ =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                Notifications.Remove(notification);
            });
        });
    }

    private void DismissNotification(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button &&
            button.DataContext is NotificationViewModel notification)
        {
            Notifications.Remove(notification);
        }
    }

    // Add / edit transaction box methods
    // Every "Add transaction" button on every tab uses this
    private void OpenAddTransaction(object? sender, RoutedEventArgs e)
    {
        editingTransaction = null;
        TransactionDialogTitle.Text = "Add transaction";
        TransactionSubmitButton.Content = "Add transaction";

        TransactionName.Text = "";
        TransactionBox.Value = null;
        TransactionDateBox.SelectedDate = DateTime.Today;
        SetTransactionType(true);
        AddTransactionOverlay.IsVisible = true;
        TransactionName.Focus();
    }

    // Same box, but filled in with the transaction that is being edited
    private void OpenEditTransaction(Transaction transaction)
    {
        editingTransaction = transaction;
        TransactionDialogTitle.Text = "Edit transaction";
        TransactionSubmitButton.Content = "Save changes";

        SetTransactionType(transaction.transactionAmount < 0);
        TransactionName.Text = transaction.transactionName;
        TransactionBox.Value = Math.Abs(transaction.transactionAmount);
        TransactionDateBox.SelectedDate = transaction.date;

        // Keeps the old category even if it isn't in the normal list
        var categories = (isExpense ? expenseCategories : incomeCategories).ToList();
        if (!categories.Contains(transaction.transactionCategory))
        {
            categories.Add(transaction.transactionCategory);
        }
        TransactionCategoryBox.ItemsSource = categories;
        TransactionCategoryBox.SelectedItem = transaction.transactionCategory;

        AddTransactionOverlay.IsVisible = true;
        TransactionName.Focus();
    }

    private void CloseAddTransaction(object? sender, RoutedEventArgs e)
    {
        AddTransactionOverlay.IsVisible = false;
    }

    private void SelectExpense(object? sender, RoutedEventArgs e)
    {
        SetTransactionType(true);
    }

    private void SelectIncome(object? sender, RoutedEventArgs e)
    {
        SetTransactionType(false);
    }

    // Switches the Expense / Income buttons and the category list that goes with them
    private void SetTransactionType(bool expense)
    {
        isExpense = expense;

        ExpenseButton.Classes.Remove("selected");
        IncomeButton.Classes.Remove("selected");
        (expense ? ExpenseButton : IncomeButton).Classes.Add("selected");

        TransactionCategoryBox.ItemsSource = expense ? expenseCategories : incomeCategories;
        TransactionCategoryBox.SelectedIndex = 0;
    }

    // Adds the value in transaction amount to the total variable
    // and updates the list of transactions
    // (also saves the changes when the box is being used to edit)
    private void AddTransaction(object? sender, RoutedEventArgs e)
    {

        transactionName = TransactionName.Text;
        string transactionCategory = TransactionCategoryBox.SelectedItem?.ToString() ?? "Other";
        DateTime transactionDate = TransactionDateBox.SelectedDate?.Date ?? DateTime.Today;
        if (string.IsNullOrWhiteSpace(transactionName))
        {
            ShowNotification("Please enter a name!");
        }
        else if (TransactionBox.Value is decimal transactionAmount && transactionAmount > 0)
        {
            // Expenses are saved as negative numbers
            if (isExpense)
            {
                transactionAmount = -transactionAmount;
            }

            if (editingTransaction != null)
            {
                editingTransaction.transactionName = transactionName.Trim();
                editingTransaction.transactionCategory = transactionCategory;
                editingTransaction.transactionAmount = transactionAmount;
                editingTransaction.date = transactionDate;
                editingTransaction = null;

                SaveTransactions();
                RefreshAll();
                AddTransactionOverlay.IsVisible = false;
                ShowNotification("Transaction updated!");
            }
            else
            {
                UpdateTransactionList(transactionName.Trim(), transactionCategory, transactionAmount, transactionDate);
                AddTransactionOverlay.IsVisible = false;
                ShowNotification("Transaction added successfully!");
            }
  
        }
        else
        {
            ShowNotification("Please enter a valid number!");
        }
    }

    // Updates a visual and internal list for transactions
    private void UpdateTransactionList(string transactionName, string transactionCategory, decimal transactionAmount, DateTime transactionDate)
    {
        allTransactions.Add(new Transaction
        {
            transactionName = transactionName,
            transactionCategory = transactionCategory,
            transactionAmount = transactionAmount,
            date = transactionDate
        });

        SaveTransactions();
        RefreshAll();
    }

    private void SaveTransactions()
    {
        TransactionStore.Save(allTransactions);
    }

    // The "···" menu and the paid button on the lists
    private void ListButtonClicked(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Button button)
        {
            return;
        }

        if (button.Classes.Contains("menu") && button.DataContext is Transaction transaction)
        {
            var editItem = new MenuItem { Header = "Edit" };
            editItem.Click += (_, _) =>
            {
                if (transaction.invoiceNumber != "")
                {
                    ShowNotification($"This is the payment for {transaction.invoiceNumber}, edit it on the Invoices tab!");
                }
                else
                {
                    OpenEditTransaction(transaction);
                }
            };

            var deleteItem = new MenuItem { Header = "Delete" };
            deleteItem.Classes.Add("danger");
            deleteItem.Click += (_, _) => AskDeleteTransaction(transaction);

            var menu = new MenuFlyout();
            menu.Items.Add(editItem);
            menu.Items.Add(deleteItem);
            menu.ShowAt(button);
        }
        else if (button.Classes.Contains("menu") && button.DataContext is Invoice invoice)
        {
            var editItem = new MenuItem { Header = "Edit" };
            editItem.Click += (_, _) => OpenEditInvoice(invoice);

            var deleteItem = new MenuItem { Header = "Delete" };
            deleteItem.Classes.Add("danger");
            deleteItem.Click += (_, _) => AskDeleteInvoice(invoice);

            var menu = new MenuFlyout();
            menu.Items.Add(editItem);
            menu.Items.Add(deleteItem);
            menu.ShowAt(button);
        }
        else if (button.Classes.Contains("payToggle") && button.DataContext is Invoice toggledInvoice)
        {
            TogglePaid(toggledInvoice);
        }
    }

    private void SaveInvoices()
    {
        InvoiceStore.Save(allInvoices);
    }

    private string GetNextInvoiceNumber()
    {
        int highest = 0;
        foreach (var invoice in allInvoices)
        {
            if (invoice.number.StartsWith("INV-") && int.TryParse(invoice.number.Substring(4), out int number))
            {
                highest = Math.Max(highest, number);
            }
        }

        return $"INV-{highest + 1:000}";
    }

    // A paid invoice becomes an income transaction, that is what makes it show in the graphs
    private void AddInvoicePayment(Invoice invoice)
    {
        allTransactions.Add(new Transaction
        {
            transactionName = invoice.client,
            transactionCategory = "Client payment",
            transactionAmount = invoice.amount,
            date = invoice.paidDate ?? DateTime.Today,
            invoiceNumber = invoice.number
        });
    }

    private void RemoveInvoicePayment(Invoice invoice)
    {
        allTransactions.RemoveAll(t => t.invoiceNumber == invoice.number);
    }

    // Sets paid / unpaid and adds or removes the payment (call RemoveInvoicePayment first if it was paid)
    private void ApplyPaidState(Invoice invoice, bool paid, DateTime? paidDate)
    {
        invoice.isPaid = paid;
        invoice.paidDate = paid ? paidDate ?? DateTime.Today : null;

        if (paid)
        {
            AddInvoicePayment(invoice);
        }
    }

    private void TogglePaid(Invoice invoice)
    {
        bool wasPaid = invoice.isPaid;
        if (wasPaid)
        {
            RemoveInvoicePayment(invoice);
        }
        ApplyPaidState(invoice, !wasPaid, null);

        SaveTransactions();
        SaveInvoices();
        RefreshAll();
        ShowNotification(wasPaid ? $"{invoice.number} marked as unpaid!" : $"{invoice.number} marked as paid!");
    }

    private void OpenAddInvoice(object? sender, RoutedEventArgs e)
    {
        editingInvoice = null;
        InvoiceDialogTitle.Text = "New invoice";
        InvoiceSubmitButton.Content = "Create invoice";

        InvoiceClientBox.Text = "";
        InvoiceAmountBox.Value = null;
        InvoiceDueBox.SelectedDate = DateTime.Today.AddDays(14);
        InvoicePaidSwitch.IsChecked = false;
        InvoiceOverlay.IsVisible = true;
        InvoiceClientBox.Focus();
    }

    private void OpenEditInvoice(Invoice invoice)
    {
        editingInvoice = invoice;
        InvoiceDialogTitle.Text = $"Edit {invoice.number}";
        InvoiceSubmitButton.Content = "Save changes";

        InvoiceClientBox.Text = invoice.client;
        InvoiceAmountBox.Value = invoice.amount;
        InvoiceDueBox.SelectedDate = invoice.dueDate;
        InvoicePaidSwitch.IsChecked = invoice.isPaid;
        InvoiceOverlay.IsVisible = true;
        InvoiceClientBox.Focus();
    }

    private void CloseInvoice(object? sender, RoutedEventArgs e)
    {
        InvoiceOverlay.IsVisible = false;
    }

    // Creates/saves/changes a new invoice
    private void SaveInvoice(object? sender, RoutedEventArgs e)
    {
        string client = InvoiceClientBox.Text?.Trim() ?? "";
        DateTime dueDate = InvoiceDueBox.SelectedDate?.Date ?? DateTime.Today;
        bool paid = InvoicePaidSwitch.IsChecked == true;

        if (client == "")
        {
            ShowNotification("Please enter a client!");
        }
        else if (InvoiceAmountBox.Value is decimal amount && amount > 0)
        {
            if (editingInvoice != null)
            {
                // Takes the old payment out, changes the invoice and adds the payment again if it is paid
                DateTime? oldPaidDate = editingInvoice.paidDate;
                if (editingInvoice.isPaid)
                {
                    RemoveInvoicePayment(editingInvoice);
                }

                editingInvoice.client = client;
                editingInvoice.amount = amount;
                editingInvoice.dueDate = dueDate;
                ApplyPaidState(editingInvoice, paid, oldPaidDate);
                editingInvoice = null;

                ShowNotification("Invoice updated!");
            }
            else
            {
                var invoice = new Invoice
                {
                    number = GetNextInvoiceNumber(),
                    client = client,
                    amount = amount,
                    dueDate = dueDate
                };
                allInvoices.Add(invoice);
                ApplyPaidState(invoice, paid, null);

                ShowNotification($"{invoice.number} created!");
            }

            SaveTransactions();
            SaveInvoices();
            RefreshAll();
            InvoiceOverlay.IsVisible = false;
        }
        else
        {
            ShowNotification("Please enter a valid number!");
        }
    }

    private void UpdateInvoicesView(DateTime start)
    {
        // All unpaid ones (soonest due first) and then the paid ones from the selected period
        var unpaid = allInvoices.Where(i => !i.isPaid).OrderBy(i => i.dueDate);
        var paid = allInvoices.Where(i => i.isPaid && (i.paidDate ?? i.dueDate) >= start).OrderByDescending(i => i.paidDate ?? i.dueDate);

        Invoices.Clear();
        foreach (var invoice in unpaid.Concat(paid))
        {
            Invoices.Add(invoice);
        }

        decimal outstanding = allInvoices.Where(i => !i.isPaid).Sum(i => i.amount);
        InvoiceSummary.Text = $"{Invoices.Count} {(Invoices.Count == 1 ? "invoice" : "invoices")} · {FormatMoney(outstanding)} outstanding";
        NoInvoicesText.IsVisible = Invoices.Count == 0;
    }

    // Delete methods (the same popup used for transactions and invoices)
    private void AskDeleteTransaction(Transaction transaction)
    {
        transactionToDelete = transaction;
        invoiceToDelete = null;

        DeleteTitle.Text = "Delete transaction?";
        DeleteMessage.Text = $"{transaction.transactionName} ({transaction.amountText}) will be removed for good.";
        if (transaction.invoiceNumber != "")
        {
            DeleteMessage.Text += $" {transaction.invoiceNumber} will go back to unpaid.";
        }
        DeleteOverlay.IsVisible = true;
    }

    private void AskDeleteInvoice(Invoice invoice)
    {
        invoiceToDelete = invoice;
        transactionToDelete = null;

        DeleteTitle.Text = "Delete invoice?";
        DeleteMessage.Text = $"{invoice.number} for {invoice.client} ({invoice.amountText}) will be removed for good.";
        if (invoice.isPaid)
        {
            DeleteMessage.Text += " Its payment will be removed from your transactions too.";
        }
        DeleteOverlay.IsVisible = true;
    }

    private void CancelDelete(object? sender, RoutedEventArgs e)
    {
        transactionToDelete = null;
        invoiceToDelete = null;
        DeleteOverlay.IsVisible = false;
    }

    private void ConfirmDelete(object? sender, RoutedEventArgs e)
    {
        if (transactionToDelete != null)
        {
            // If it was the payment of an invoice, that invoice is unpaid again
            var linkedInvoice = allInvoices.FirstOrDefault(i => transactionToDelete.invoiceNumber != "" && i.number == transactionToDelete.invoiceNumber);
            if (linkedInvoice != null)
            {
                linkedInvoice.isPaid = false;
                linkedInvoice.paidDate = null;
            }

            allTransactions.Remove(transactionToDelete);
            transactionToDelete = null;

            SaveTransactions();
            SaveInvoices();
            RefreshAll();
            ShowNotification("Transaction deleted!");
        }
        else if (invoiceToDelete != null)
        {
            RemoveInvoicePayment(invoiceToDelete);
            allInvoices.Remove(invoiceToDelete);
            invoiceToDelete = null;

            SaveTransactions();
            SaveInvoices();
            RefreshAll();
            ShowNotification("Invoice deleted!");
        }

        DeleteOverlay.IsVisible = false;
    }

    private void ViewAllTransactions(object? sender, RoutedEventArgs e)
    {
        MainTabs.SelectedIndex = 1;
    }

    // Export methods
    // Saves what the Transactions tab is showing as a csv file that Excel can open
    private void ExportCsv(object? sender, RoutedEventArgs e)
    {
        if (Transactions.Count == 0)
        {
            ShowNotification("There are no transactions to export!");
            return;
        }

        string folder = GetExportFolder();

        try
        {
            System.IO.Directory.CreateDirectory(folder);
            string filePath = System.IO.Path.Combine(folder, $"Auditly transactions {DateTime.Now:yyyy-MM-dd HHmm}.csv");

            var csv = new StringBuilder();
            csv.AppendLine("Date,Name,Category,Type,Amount");
            foreach (var transaction in Transactions)
            {
                csv.AppendLine(string.Join(",",
                    transaction.date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    CsvText(transaction.transactionName),
                    CsvText(transaction.transactionCategory),
                    transaction.isIncome ? "Income" : "Expense",
                    transaction.transactionAmount.ToString("0.00", CultureInfo.InvariantCulture)));
            }

            // The extra "true" adds the marker Excel needs to show special characters correctly
            System.IO.File.WriteAllText(filePath, csv.ToString(), new UTF8Encoding(true));
            ShowNotification($"Exported {Transactions.Count} transactions to {folder}");
        }
        catch
        {
            ShowNotification("Couldn't export, check the export location in Settings!");
        }
    }

    // Wraps text for a csv cell, the first part also stops Excel from running things like =1+1
    private string CsvText(string text)
    {
        if (text.Length > 0 && "=+-@".Contains(text[0]))
        {
            text = "'" + text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private string GetDesktopFolder()
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        return string.IsNullOrEmpty(desktop) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : desktop;
    }

    private string GetExportFolder()
    {
        return string.IsNullOrWhiteSpace(settings.exportFolder) ? GetDesktopFolder() : settings.exportFolder;
    }

    private void UpdateExportFolderText()
    {
        ExportFolderText.Text = string.IsNullOrWhiteSpace(settings.exportFolder)
            ? $"Desktop ({GetDesktopFolder()})"
            : settings.exportFolder;
    }

    private async void ChooseExportFolder(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose where exports are saved",
            AllowMultiple = false
        });

        string? path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        if (path != null)
        {
            settings.exportFolder = path;
            settings.Save();
            UpdateExportFolderText();
            ShowNotification("Export location updated!");
        }
    }

    private void UseDesktopForExport(object? sender, RoutedEventArgs e)
    {
        settings.exportFolder = "";
        settings.Save();
        UpdateExportFolderText();
        ShowNotification("Exports will go to your Desktop!");
    }

    // Reset methods
    private void AskResetData(object? sender, RoutedEventArgs e)
    {
        ResetOverlay.IsVisible = true;
    }

    private void CancelReset(object? sender, RoutedEventArgs e)
    {
        ResetOverlay.IsVisible = false;
    }

    // Wipes the saved transactions and puts every setting back to its default
    private void ConfirmReset(object? sender, RoutedEventArgs e)
    {
        allTransactions.Clear();
        SaveTransactions();
        allInvoices.Clear();
        SaveInvoices();

        settings = new AppSettings();
        settings.Save();

        CompanyNameBox.Text = settings.companyName;
        DarkModeSwitch.IsChecked = settings.darkMode;
        ApplyTheme(settings.darkMode);
        UpdateCompanyName();
        UpdateExportFolderText();

        RefreshAll();
        ResetOverlay.IsVisible = false;
        ShowNotification("All data has been reset!");
    }

    // Settings methods
    private void SaveSettings(object? sender, RoutedEventArgs e)
    {
        string newName = CompanyNameBox.Text?.Trim() ?? "";

        if (newName == "")
        {
            ShowNotification("Please enter a company name!");
        }
        else
        {
            settings.companyName = newName;
            settings.Save();
            UpdateCompanyName();
            ShowNotification("Settings saved!");
        }
    }

    private void DarkModeChanged(object? sender, RoutedEventArgs e)
    {
        if (!isReady)
        {
            return;
        }

        bool dark = DarkModeSwitch.IsChecked == true;
        ApplyTheme(dark);
        settings.darkMode = dark;
        settings.Save();
    }

    private void ApplyTheme(bool dark)
    {
        var theme = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        RequestedThemeVariant = theme;
        if (Application.Current != null)
        {
            Application.Current.RequestedThemeVariant = theme;
        }
    }

    // Puts the company name above the title on every tab
    private void UpdateCompanyName()
    {
        string name = settings.companyName.ToUpper();
        CompanyNameOverview.Text = name;
        CompanyNameTransactions.Text = name;
        CompanyNameInvoices.Text = name;
        CompanyNameReports.Text = name;
        CompanyNameSettings.Text = name;
    }

    // Period methods
    // All the period boxes (one on each tab) stay on the same choice
    private void PeriodChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!isReady || sender is not ComboBox box || box.SelectedIndex < 0 || box.SelectedIndex == selectedPeriod)
        {
            return;
        }

        selectedPeriod = box.SelectedIndex;
        foreach (var other in new[] { PeriodOverview, PeriodTransactions, PeriodInvoices, PeriodReports, PeriodSettings })
        {
            if (other.SelectedIndex != selectedPeriod)
            {
                other.SelectedIndex = selectedPeriod;
            }
        }

        RefreshAll();
    }

    // First day of the first month in the selected period
    private DateTime GetPeriodStart()
    {
        DateTime today = DateTime.Today;
        DateTime thisMonth = new DateTime(today.Year, today.Month, 1);

        return selectedPeriod switch
        {
            0 => thisMonth.AddMonths(-2),
            1 => thisMonth.AddMonths(-5),
            2 => thisMonth.AddMonths(-11),
            _ => new DateTime(today.Year, 1, 1)
        };
    }

    // Refresh methods
    private void RefreshAll()
    {
        if (!isReady)
        {
            return;
        }

        DateTime start = GetPeriodStart();
        DateTime now = DateTime.Now;

        // "vs last month" compares against the same period, one month ago
        Totals current = GetTotals(start, now);
        Totals previous = GetTotals(start.AddMonths(-1), now.AddMonths(-1));

        UpdateTransactionsView(start);
        UpdateInvoicesView(start);
        UpdateOverview(current, previous);
        UpdateReports(current, previous);
        UpdateChart(start);
    }

    private void UpdateTransactionsView(DateTime start)
    {
        // Reverses first so that the newest added one comes first when the dates are the same
        var newestFirst = allTransactions.AsEnumerable().Reverse().OrderByDescending(t => t.date).ToList();

        Transactions.Clear();
        foreach (var transaction in newestFirst.Where(t => t.date >= start))
        {
            Transactions.Add(transaction);
        }

        RecentTransactions.Clear();
        foreach (var transaction in newestFirst.Take(5))
        {
            RecentTransactions.Add(transaction);
        }
    }

    private string FormatMoney(decimal value)
    {
        return (value < 0 ? "-" : "") + "$" + Math.Abs(value).ToString("N2");
    }

    // Overview methods
    private void UpdateOverview(Totals current, Totals previous)
    {
        totalNumber = current.balance;
        decimal netProfit = current.income - current.expenses;
        decimal previousNetProfit = previous.income - previous.expenses;

        TotalBalance.Text = FormatMoney(totalNumber);
        OverviewIncome.Text = FormatMoney(current.income);
        OverviewExpenses.Text = FormatMoney(current.expenses);
        OverviewProfit.Text = FormatMoney(netProfit);

        SetChange(OverviewBalanceChange, GetChange(current.balance, previous.balance));
        SetChange(OverviewIncomeChange, GetChange(current.income, previous.income));
        SetChange(OverviewExpensesChange, GetChange(current.expenses, previous.expenses), true);
        SetChange(OverviewProfitChange, GetChange(netProfit, previousNetProfit));
    }

    // Report methods
    // Everything here is the combination of a week and a half of 
    // bashing my head against a wall (figuratively) trying to figure out
    // how this stuff works. In the end I got help from peers who are way more experienced than I am.
    private Totals GetTotals(DateTime from, DateTime to)
    {
        var inRange = allTransactions.Where(t => t.date >= from && t.date <= to).ToList();

        decimal income = inRange.Where(t => t.isIncome).Sum(t => t.transactionAmount);
        decimal expenses = -inRange.Where(t => !t.isIncome).Sum(t => t.transactionAmount);
        decimal balance = allTransactions.Where(t => t.date <= to).Sum(t => t.transactionAmount);
        int months = (to.Year - from.Year) * 12 + to.Month - from.Month + 1;

        return new Totals(income, expenses, balance, months);
    }

    private decimal GetMargin(Totals totals)
    {
        return totals.income > 0 ? (totals.income - totals.expenses) / totals.income * 100 : 0;
    }

    private decimal GetAvgRevenue(Totals totals)
    {
        return totals.income / totals.months;
    }

    // How many months the balance lasts at the current spending, null if there is no spending
    private decimal? GetRunway(Totals totals)
    {
        return totals.expenses > 0 ? Math.Max(totals.balance, 0) / (totals.expenses / totals.months) : null;
    }

    private decimal? GetChange(decimal? current, decimal? previous)
    {
        if (current == null || previous == null || previous == 0)
        {
            return null;
        }

        return (current - previous) / Math.Abs(previous.Value) * 100;
    }

    private void UpdateReports(Totals current, Totals previous)
    {
        GrossMargin.Text = $"{GetMargin(current):0.0}%";
        AvgRevenue.Text = $"${GetAvgRevenue(current):N0}";
        decimal? runway = GetRunway(current);
        Runway.Text = runway == null ? "—" : $"{runway:0.0} mo";

        SetChange(GrossMarginChange, GetChange(GetMargin(current), GetMargin(previous)));
        SetChange(AvgRevenueChange, GetChange(GetAvgRevenue(current), GetAvgRevenue(previous)));
        SetChange(RunwayChange, GetChange(runway, GetRunway(previous)));
    }

    // Sets the arrow, color and percent in one of the "vs last month" rows
    // (lowerIsBetter is for things like expenses where going down is the good one)
    private void SetChange(StackPanel row, decimal? change, bool lowerIsBetter = false)
    {
        var badge = (Border)row.Children[0];
        var arrow = (Path)badge.Child!;
        var text = (TextBlock)row.Children[1];

        foreach (var color in new[] { "up", "down" })
        {
            badge.Classes.Remove(color);
            arrow.Classes.Remove(color);
            text.Classes.Remove(color);
        }

        if (change == null)
        {
            arrow.IsVisible = false;
            text.Text = "—";
            return;
        }

        // "up" is the green style and "down" is the red one
        bool good = lowerIsBetter ? change <= 0 : change >= 0;
        string newColor = good ? "up" : "down";
        badge.Classes.Add(newColor);
        arrow.Classes.Add(newColor);
        text.Classes.Add(newColor);

        arrow.IsVisible = true;
        arrow.Data = Geometry.Parse(change >= 0 ? "M0,5 L4,1 L8,5" : "M0,1 L4,5 L8,1");
        text.Text = $"{Math.Abs(change.Value):0.0}%";
    }

    // Works out the cash flow graph from the transactions, one point per month
    // and draws it on both the Overview and Reports tabs
    private void UpdateChart(DateTime start)
    {
        // failsafe: show at least 3 months so there is a line to draw
        DateTime today = DateTime.Today;
        DateTime firstMonth = new DateTime(today.Year, today.Month, 1).AddMonths(-2);
        if (start < firstMonth)
        {
            firstMonth = start;
        }
        int count = (today.Year - firstMonth.Year) * 12 + today.Month - firstMonth.Month + 1;

        var incomeByMonth = new decimal[count];
        var expensesByMonth = new decimal[count];
        foreach (var transaction in allTransactions)
        {
            int index = (transaction.date.Year - firstMonth.Year) * 12 + transaction.date.Month - firstMonth.Month;
            if (index < 0 || index >= count)
            {
                continue;
            }

            if (transaction.isIncome)
            {
                incomeByMonth[index] += transaction.transactionAmount;
            }
            else
            {
                expensesByMonth[index] -= transaction.transactionAmount;
            }
        }

        var data = new ChartData(firstMonth, count, incomeByMonth, expensesByMonth);
        DrawChart(data, ChartTop, ChartMid, ChartLow, IncomeArea, IncomeLine, ExpenseLine, ChartMonths);
        DrawChart(data, OverviewChartTop, OverviewChartMid, OverviewChartLow, OverviewIncomeArea, OverviewIncomeLine, OverviewExpenseLine, OverviewChartMonths);

        CashFlowSubtitle.Text = $"Money in and out over {periodNames[selectedPeriod]}.";
        OverviewCashFlowSubtitle.Text = $"Money in and out over {periodNames[selectedPeriod]}.";
    }

    // Draws the lines and labels of one cash flow graph
    private void DrawChart(ChartData data, TextBlock topLabel, TextBlock midLabel, TextBlock lowLabel,
        Path area, Path incomeLine, Path expenseLine, UniformGrid months)
    {
        // Rounds the top of the graph up so the side labels are nice numbers
        decimal highest = Math.Max(data.income.Max(), data.expenses.Max());
        decimal step = GetNiceStep(highest / 3);
        decimal top = step * 3;
        topLabel.Text = FormatShort(top);
        midLabel.Text = FormatShort(step * 2);
        lowLabel.Text = FormatShort(step);

        var incomePoints = new List<Point>();
        var expensePoints = new List<Point>();
        for (int i = 0; i < data.count; i++)
        {
            // Points sit in the middle of their month label
            double x = (i + 0.5) * 600 / data.count;
            incomePoints.Add(new Point(x, 200 - (double)(data.income[i] / top) * 200));
            expensePoints.Add(new Point(x, 200 - (double)(data.expenses[i] / top) * 200));
        }

        string line = BuildLine(incomePoints);
        incomeLine.Data = Geometry.Parse(pathBounds + line);
        area.Data = Geometry.Parse(pathBounds + line +
            FormattableString.Invariant($" L{incomePoints.Last().X:0.##},200 L{incomePoints.First().X:0.##},200 Z"));
        expenseLine.Data = Geometry.Parse(pathBounds + BuildLine(expensePoints));

        months.Children.Clear();
        months.Columns = data.count;
        for (int i = 0; i < data.count; i++)
        {
            var label = new TextBlock
            {
                Text = data.firstMonth.AddMonths(i).ToString("MMM"),
                FontSize = 11,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
            };
            label.Classes.Add("pageSubtitle");
            months.Children.Add(label);
        }
    }

    // Turns points into a smooth curve cause we like smooth curves !
    private string BuildLine(List<Point> points)
    {
        string data = FormattableString.Invariant($"M{points[0].X:0.##},{points[0].Y:0.##}");

        for (int i = 0; i < points.Count - 1; i++)
        {
            Point p0 = points[Math.Max(i - 1, 0)];
            Point p1 = points[i];
            Point p2 = points[i + 1];
            Point p3 = points[Math.Min(i + 2, points.Count - 1)];

            double c1y = Math.Clamp(p1.Y + (p2.Y - p0.Y) / 6, 0, 200);
            double c2y = Math.Clamp(p2.Y - (p3.Y - p1.Y) / 6, 0, 200);
            double c1x = p1.X + (p2.X - p0.X) / 6;
            double c2x = p2.X - (p3.X - p1.X) / 6;

            data += FormattableString.Invariant($" C{c1x:0.##},{c1y:0.##} {c2x:0.##},{c2y:0.##} {p2.X:0.##},{p2.Y:0.##}");
        }

        return data;
    }

    // Picks a round step (1, 2, 2.5, 5 times a power of ten) for the side labels
    private decimal GetNiceStep(decimal rawStep)
    {
        if (rawStep <= 0)
        {
            return 1000;
        }

        decimal magnitude = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)rawStep)));
        decimal normal = rawStep / magnitude;
        decimal nice = normal <= 1 ? 1 : normal <= 2 ? 2 : normal <= 2.5m ? 2.5m : normal <= 5 ? 5 : 10;

        return nice * magnitude;
    }
    private string FormatShort(decimal value)
    {
        return value >= 1000 ? $"${value / 1000:0.#}k" : $"${value:0}";
    }
}
