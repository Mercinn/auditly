using System;
using System.Text.Json.Serialization;

namespace FinancialApplication
{
    public class Invoice
    {
        public string number { get; set;} = "";
        public string client { get; set;} = "";
        public decimal amount { get; set;}
        public DateTime dueDate { get; set;}
        public bool isPaid { get; set;}
        public DateTime? paidDate { get; set;}

        // These are only used by the invoice cards in the UI
        [JsonIgnore]
        public bool isOverdue => !isPaid && dueDate.Date < DateTime.Today;
        [JsonIgnore]
        public bool isDue => !isPaid && !isOverdue;
        [JsonIgnore]
        public string amountText => $"${amount:N2}";
        [JsonIgnore]
        public string statusText => isPaid ? "Paid" : isOverdue ? "Overdue" : $"Due {dueDate:MMM d}";
        [JsonIgnore]
        public string toggleText => isPaid ? "Mark as unpaid" : "Mark as paid";
        [JsonIgnore]
        public string detailText
        {
            get
            {
                if (isPaid)
                {
                    return $"Paid on {paidDate ?? dueDate:MMM d, yyyy}";
                }

                int days = (dueDate.Date - DateTime.Today).Days;
                if (days < 0)
                {
                    return days == -1 ? "1 day overdue" : $"{-days} days overdue";
                }

                return days == 0 ? "Due today" : days == 1 ? "Due tomorrow" : $"Due in {days} days";
            }
        }
    }
}
