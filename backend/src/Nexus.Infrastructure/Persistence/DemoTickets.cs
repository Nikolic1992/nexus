using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Persistence;

internal abstract record DemoStep(double AfterHours, string By);

internal sealed record Reply(double AfterHours, string By, string Text) : DemoStep(AfterHours, By);

internal sealed record Note(double AfterHours, string By, string Text) : DemoStep(AfterHours, By);

internal sealed record Move(double AfterHours, string By, TicketStatus To) : DemoStep(AfterHours, By);

internal sealed record Give(double AfterHours, string By, string? Team, string? Assignee) : DemoStep(AfterHours, By);

internal sealed record Raise(double AfterHours, string By, TicketPriority To) : DemoStep(AfterHours, By);

internal sealed record DemoTicket(
    double AgeHours,
    string Department,
    string Category,
    string Requester,
    TicketPriority Priority,
    string Subject,
    string Description,
    params DemoStep[] Steps)
{
    public string[] Tags { get; init; } = [];

    public double? DueInHours { get; init; }
}

/// <summary>
/// What the demonstration organisation has been working on. People are given by the part of their address
/// before the "@". Steps are hours after the ticket was opened.
/// </summary>
internal static class DemoTickets
{
    private const TicketPriority Critical = TicketPriority.Critical;
    private const TicketPriority High = TicketPriority.High;
    private const TicketPriority Medium = TicketPriority.Medium;
    private const TicketPriority Low = TicketPriority.Low;

    private const TicketStatus Open = TicketStatus.Open;
    private const TicketStatus InProgress = TicketStatus.InProgress;
    private const TicketStatus PendingCustomer = TicketStatus.PendingCustomer;
    private const TicketStatus PendingInternal = TicketStatus.PendingInternal;
    private const TicketStatus Resolved = TicketStatus.Resolved;
    private const TicketStatus Closed = TicketStatus.Closed;
    private const TicketStatus Reopened = TicketStatus.Reopened;

    /// <summary>Pairs of positions in <see cref="All"/> that belong together.</summary>
    public static readonly (int First, int Second)[] Related = [(22, 24), (12, 17)];

    /// <summary>Oldest first, so that numbers follow age.</summary>
    public static readonly DemoTicket[] All =
    [
        new(790, "IT", "Hardware", "requester", Medium,
            "Laptop battery lasts less than an hour",
            "My laptop is about three years old. Since last week the battery goes from full to empty in under an hour, even with only a browser open.",
            new Give(3, "manager", "Service Desk", "agent"),
            new Move(3.2, "agent", InProgress),
            new Reply(4, "agent", "Thanks for the details. The battery report shows 41% of its original capacity, so I have ordered a replacement. It should arrive within three working days."),
            new Reply(76, "agent", "The new battery is here. Can you bring the laptop to the service desk before noon tomorrow? It takes ten minutes."),
            new Reply(98, "requester", "Done, and it already holds much longer. Thank you!"),
            new Move(99, "agent", Resolved),
            new Move(170, "manager", Closed)) { Tags = ["laptop", "battery"] },

        new(700, "HR", "Leave", "marcus.reid", Low,
            "How many days of leave carry over into next year?",
            "I have eleven days left and will not manage to take all of them this year. How many can I keep, and until when do I have to use them?",
            new Give(5, "ingrid.solberg", "People Operations", "ingrid.solberg"),
            new Reply(6, "ingrid.solberg", "Up to five days carry over and have to be used by the end of March. If work prevented you from taking the rest, your manager can ask us for an exception."),
            new Move(6.1, "ingrid.solberg", Resolved),
            new Move(180, "ingrid.solberg", Closed)) { Tags = ["leave"] },

        new(610, "FIN", "Expenses", "hannah.fischer", Medium,
            "Expense claim rejected without a reason",
            "My claim for the Vienna trip was rejected this morning. The message contains no explanation. All receipts were attached.",
            new Give(2, "leila.haddad", "Accounts Payable", "leila.haddad"),
            new Move(2.5, "leila.haddad", InProgress),
            new Note(3, "leila.haddad", "The hotel invoice is made out to a private address. Travel policy section 4 needs the company address on it."),
            new Reply(3.5, "leila.haddad", "The hotel invoice has to be made out to the company. Could you ask the hotel to correct it and attach the new version here?"),
            new Move(3.6, "leila.haddad", PendingCustomer),
            new Reply(52, "hannah.fischer", "The hotel sent a corrected invoice. I have submitted the claim again."),
            new Move(55, "leila.haddad", Resolved),
            new Move(220, "leila.haddad", Closed)) { Tags = ["travel", "expenses"] },

        new(520, "OPS", "Facilities", "requester", Medium,
            "Meeting room 3.2: display does not switch on",
            "The display in meeting room 3.2 stays black. The remote control and the cable both look fine. We have customer visits there on most afternoons.",
            new Give(4, "manager", "Facilities", "jonas.weber"),
            new Move(20, "jonas.weber", InProgress),
            new Reply(21, "jonas.weber", "The power supply is broken. A technician will replace it on Thursday morning. Room 3.4 is reserved for you until then."),
            new Move(68, "jonas.weber", Resolved),
            new Move(200, "jonas.weber", Closed)) { Tags = ["meeting-room"] },

        new(430, "IT", "Access and accounts", "owen.clarke", High,
            "Cannot sign in after changing my password",
            "I changed my password as requested. Since then email works, but the file server and the time tracking system refuse me.",
            new Give(0.5, "agent", "Service Desk", "agent"),
            new Move(0.6, "agent", InProgress),
            new Reply(1, "agent", "Your computer was still using the old password. I have cleared the stored credentials. Please restart and sign in once with the new one."),
            new Reply(2, "owen.clarke", "Works everywhere now."),
            new Move(2.2, "agent", Resolved),
            new Move(172, "manager", Closed)) { Tags = ["password"] },

        new(400, "CS", "Order issue", "marcus.reid", High,
            "Customer received two identical orders",
            "A customer called because the same order was delivered and charged twice. They ordered once. They would like to keep one and return the other.",
            new Give(1, "priya.nair", "Customer Care", "priya.nair"),
            new Move(1.1, "priya.nair", InProgress),
            new Note(5, "priya.nair", "The shop recorded two submissions within the same second. I passed the log extract to the web team."),
            new Reply(6, "priya.nair", "A return label is on its way to the customer, and the second payment will be refunded once the parcel is scanned."),
            new Move(120, "priya.nair", Resolved)) { Tags = ["refund", "orders"] },

        new(350, "FIN", "Payroll", "requester", High,
            "Overtime missing from last payslip",
            "Last month I worked nine hours of approved overtime. It does not appear on my payslip.",
            new Give(3, "leila.haddad", "Payroll", "leila.haddad"),
            new Move(4, "leila.haddad", InProgress),
            new Reply(28, "leila.haddad", "The approval reached us one day after the payroll run. The amount will be paid together with this month's salary."),
            new Move(28.1, "leila.haddad", Resolved),
            new Reply(60, "requester", "Thank you. Could I get this confirmed on the payslip itself?"),
            new Move(61, "leila.haddad", Reopened),
            new Move(66, "leila.haddad", InProgress)) { Tags = ["payroll"] },

        new(310, "IT", "Software", "hannah.fischer", Medium,
            "Licence for the diagram editor",
            "I need the diagram editor for the process documentation project, which runs until the end of the quarter.",
            new Give(6, "tomas.novak", "Service Desk", "tomas.novak"),
            new Move(6.4, "tomas.novak", InProgress),
            new Move(6.5, "tomas.novak", PendingInternal),
            new Note(7, "tomas.novak", "No free licences left. Asked procurement whether we extend by five seats or move two unused ones."),
            new Reply(8, "tomas.novak", "I have asked for an additional licence and will tell you as soon as it is approved.")) { Tags = ["licence"] },

        new(280, "HR", "Onboarding", "manager", High,
            "New colleague starts on the first of the month",
            "A new infrastructure engineer joins us. Please prepare the contract documents, the badge and the schedule for the first week.",
            new Give(2, "ingrid.solberg", "Recruiting", "ingrid.solberg"),
            new Move(3, "ingrid.solberg", InProgress),
            new Reply(30, "ingrid.solberg", "Contract signed and badge ordered. I will send you the schedule on Monday.")) { Tags = ["onboarding"], DueInHours = 96 },

        new(250, "OPS", "Supplies", "owen.clarke", Low,
            "Printer paper and toner for the second floor",
            "The cupboard on the second floor is nearly empty: two packs of paper and no black toner.",
            new Give(12, "jonas.weber", "Logistics", "jonas.weber"),
            new Move(30, "jonas.weber", Resolved)) { Tags = ["office"] },

        new(222, "IT", "Network and VPN", "marcus.reid", High,
            "VPN disconnects every few minutes from home",
            "Since the last update the VPN drops roughly every five minutes. My home connection is stable; video calls outside the VPN work.",
            new Give(1, "agent", "Service Desk", "agent"),
            new Move(1.5, "agent", InProgress),
            new Reply(2, "agent", "Could you tell me which version the VPN client shows under \"About\"?"),
            new Move(2.1, "agent", PendingCustomer),
            new Reply(20, "marcus.reid", "It says 5.2.1."),
            new Move(21, "agent", InProgress),
            new Note(22, "agent", "Same version as in the other two reports. 5.2.2 fixes a keep-alive problem. Testing it with the pilot group first.")) { Tags = ["vpn", "remote-work"] },

        new(200, "CS", "Account question", "hannah.fischer", Medium,
            "Customer wants invoices sent to a second address",
            "A customer asked for invoices to go to their accounting office as well as to them.",
            new Give(4, "priya.nair", "Customer Care", "priya.nair"),
            new Reply(5, "priya.nair", "This is possible. Which address should be added? The customer has to confirm it in writing."),
            new Move(5.1, "priya.nair", Open),
            new Move(5.2, "priya.nair", PendingCustomer)) { Tags = ["invoices"] },

        new(176, "IT", "Hardware", "requester", Medium,
            "Second monitor for my desk",
            "I compare documents side by side all day. A second monitor would help a lot. A 27-inch model like the one next to me would be ideal.",
            new Give(5, "manager", "Service Desk", "tomas.novak"),
            new Move(24, "tomas.novak", Open),
            new Reply(25, "tomas.novak", "Approved. The next delivery is expected on Friday and I will bring the monitor to your desk.")) { Tags = ["monitor", "hardware"], DueInHours = 40 },

        new(150, "FIN", "Invoices", "owen.clarke", High,
            "Supplier has sent a second reminder",
            "Our cleaning company sent a second reminder for an invoice from two months ago. They mention late fees from next week.",
            new Give(2, "leila.haddad", "Accounts Payable", "leila.haddad"),
            new Move(3, "leila.haddad", InProgress),
            new Note(4, "leila.haddad", "The invoice was booked to the wrong cost centre and has been waiting for approval there.")) { Tags = ["invoices", "supplier"], DueInHours = 20 },

        new(132, "HR", "Contracts", "hannah.fischer", Medium,
            "Confirmation of employment for a rental contract",
            "My landlord asks for a confirmation of employment that shows start date and contract type. Salary does not have to be on it.",
            new Give(3, "ingrid.solberg", "People Operations", "ingrid.solberg"),
            new Move(20, "ingrid.solberg", Resolved)) { Tags = ["documents"] },

        new(121, "OPS", "Facilities", "marcus.reid", High,
            "Heating does not work on the fourth floor",
            "It has been 16 degrees in the whole west wing since this morning. Several people are working in coats.",
            new Give(0.5, "manager", "Facilities", "jonas.weber"),
            new Move(0.7, "jonas.weber", InProgress),
            new Reply(2, "jonas.weber", "A valve is stuck. The heating company comes this afternoon. Electric heaters are available at reception."),
            new Move(9, "jonas.weber", Resolved),
            new Reply(47, "marcus.reid", "It is cold again since this morning."),
            new Move(48, "jonas.weber", Reopened),
            new Raise(48.1, "jonas.weber", Critical)) { Tags = ["heating"] },

        new(104, "IT", "Access and accounts", "requester", Medium,
            "Access to the shared marketing folder",
            "I am joining the campaign team for two months and need to read and edit files in the shared marketing folder.",
            new Give(1, "agent", "Service Desk", "agent"),
            new Move(1.1, "agent", Open),
            new Move(1.2, "agent", PendingInternal),
            new Note(1.3, "agent", "Waiting for approval from the folder owner. Reminder sent."),
            new Reply(1.5, "agent", "The owner of the folder has to approve this. I have asked and will report back.")) { Tags = ["permissions"] },

        new(92, "IT", "Hardware", "owen.clarke", Low,
            "Docking station does not detect the external monitor",
            "The monitor works when I connect it directly, but not through the docking station. The keyboard on the dock works.",
            new Give(6, "tomas.novak", "Service Desk", "tomas.novak"),
            new Move(26, "tomas.novak", InProgress),
            new Reply(27, "tomas.novak", "This model needs a firmware update for newer monitors. Can I connect to your computer today at 15:00?"),
            new Move(27.1, "tomas.novak", PendingCustomer)) { Tags = ["hardware", "monitor"] },

        new(80, "CS", "Complaint", "requester", High,
            "Customer reports a damaged delivery",
            "The parcel arrived open and one of three items is broken. The customer sent photos and needs the replacement before the weekend.",
            new Give(1, "priya.nair", "Customer Care", "priya.nair"),
            new Move(1.2, "priya.nair", InProgress),
            new Reply(2, "priya.nair", "A replacement has been sent by express. The customer does not need to return the damaged item.")) { Tags = ["orders", "damage"], DueInHours = 6 },

        new(66, "FIN", "Procurement", "manager", Medium,
            "Approve the renewal of the backup service",
            "The contract for the backup service ends in five weeks. The offer for another two years is 8% higher than the last one.",
            new Give(8, "leila.haddad", "Accounts Payable", "leila.haddad"),
            new Move(9, "leila.haddad", Open)) { Tags = ["contracts", "supplier"], DueInHours = 240 },

        new(54, "HR", "Leave", "requester", Medium,
            "Parental leave: which documents are needed?",
            "Our child is due in spring. Which documents do you need from me, and how long before the start should I submit them?",
            new Give(3, "ingrid.solberg", "People Operations", "ingrid.solberg"),
            new Reply(5, "ingrid.solberg", "Congratulations! We need the form from the intranet and a copy of the certificate with the expected date, seven weeks before your leave starts."),
            new Move(5.1, "ingrid.solberg", Open),
            new Move(5.2, "ingrid.solberg", PendingCustomer)) { Tags = ["leave", "documents"] },

        new(47, "IT", "Software", "hannah.fischer", Medium,
            "Spreadsheet add-in crashes on large files",
            "The reporting add-in closes the spreadsheet program when a file has more than about 50,000 rows. Smaller files work.",
            new Give(2, "agent", "Service Desk", "agent"),
            new Move(3, "agent", InProgress)) { Tags = ["spreadsheet", "reports"] },

        new(30, "IT", "Network and VPN", "owen.clarke", Critical,
            "File server is very slow for the whole office",
            "Opening a document from the file server takes more than a minute. Everyone in our team has the same problem since about nine o'clock.",
            new Give(0.2, "manager", "Infrastructure", "tomas.novak"),
            new Move(0.3, "tomas.novak", InProgress),
            new Note(1, "tomas.novak", "One disk of the array is rebuilding. Throughput should recover once it is done, in about six hours. A spare is in place."),
            new Reply(1.1, "tomas.novak", "We found the cause and performance will be reduced until this evening. No files are affected.")) { Tags = ["file-server", "outage"], DueInHours = 4 },

        new(28, "OPS", "Logistics", "hannah.fischer", Medium,
            "Courier did not collect the parcels",
            "Yesterday's parcels are still at reception. The courier was booked for 16:00 and nobody came.",
            new Give(1, "jonas.weber", "Logistics", "jonas.weber"),
            new Move(2, "jonas.weber", Open)) { Tags = ["courier"] },

        new(26, "IT", "Network and VPN", "requester", High,
            "Saving to the network drive fails",
            "Since this morning I get \"The network path was not found\" when I save to the network drive. Reading files works, but slowly.",
            new Give(0.5, "agent", "Service Desk", "agent"),
            new Move(0.6, "agent", InProgress),
            new Reply(1, "agent", "This is caused by the file server problem we are working on. Please save locally for now. I will let you know when it is solved.")) { Tags = ["file-server"] },

        new(21, "CS", "Order issue", "owen.clarke", Medium,
            "Discount code is not accepted in the shop",
            "Three customers wrote that the code from the newsletter is \"not valid\". I tried it and get the same message.",
            new Give(1, "priya.nair", "Customer Care", null),
            new Move(1.5, "priya.nair", Open)) { Tags = ["orders", "newsletter"] },

        new(15, "FIN", "Expenses", "marcus.reid", Low,
            "Can I claim a train ticket bought with points?",
            "I paid part of a business trip with my private bonus points. Is there a way to claim the value?"),

        new(11, "IT", "Access and accounts", "manager", High,
            "Remove access for a contractor who has left",
            "The contractor on the warehouse project finished on Friday. Please remove their account, VPN access and badge.",
            new Give(1, "agent", "Service Desk", "agent")) { Tags = ["permissions", "vpn"], DueInHours = 13 },

        new(7, "HR", "Onboarding", "marcus.reid", Medium,
            "First-aid training for two new colleagues",
            "Two people in our team would like to become first-aiders. When is the next course and how do they register?") { Tags = ["training"] },

        new(5, "IT", "Software", "requester", Low,
            "Preferred font missing in presentations",
            "The company font is missing on my computer, so presentations from colleagues look broken."),

        new(3, "OPS", "Facilities", "owen.clarke", High,
            "Badge reader at the rear entrance rejects everyone",
            "The reader blinks red for every badge. People are propping the door open, which is probably not a good idea.") { Tags = ["badge", "security"] },

        new(1.2, "IT", "Hardware", "marcus.reid", Critical,
            "Reception computer does not start",
            "The computer at reception shows only a black screen. Visitors cannot be registered at the moment.") { Tags = ["hardware", "reception"], DueInHours = 3 },

        new(0.4, "CS", "Complaint", "hannah.fischer", Medium,
            "Customer has waited two weeks for an answer",
            "A customer called and was quite upset. They wrote to us two weeks ago about a wrong invoice and heard nothing.") { Tags = ["invoices"] },
    ];
}
