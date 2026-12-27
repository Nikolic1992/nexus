using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Persistence;

/// <param name="AgeDays">How long ago it was written.</param>
/// <param name="Department">A key, or nothing for an article that concerns the whole organisation.</param>
/// <param name="Author">The part of their address before the "@".</param>
internal sealed record DemoArticle(
    double AgeDays, string? Department, string? Category, string Author, ArticleState State, string Title, string Body);

/// <summary>Help articles of the demonstration organisation. They answer questions that its tickets ask.</summary>
internal static class DemoArticles
{
    private const ArticleState Draft = ArticleState.Draft;
    private const ArticleState Published = ArticleState.Published;

    public static readonly DemoArticle[] All =
    [
        new(40, null, null, "admin", Published, "How to write a ticket that gets solved quickly",
            """
            A good ticket saves everybody a round of questions.

            ## Before you write

            Look for an answer here first. While you type a subject, NEXUS suggests articles that may help.

            ## What to include

            - **What you were doing** and what you expected to happen
            - **What happened instead**, with the exact words of any message
            - Since when, and whether colleagues have it too
            - A screenshot, if there is something to see

            ## What to leave out

            Never write a password into a ticket. *Nobody here will ask you for one.*
            """),
        new(33, "IT", "Network and VPN", "tomas.novak", Published, "Connect to the VPN from home",
            """
            You need the VPN to reach shared drives and internal pages from outside the office.

            ## Connect

            1. Open the VPN client from the Start menu.
            2. Choose the profile **Office**.
            3. Sign in with your work account and confirm the request on your phone.

            ## If it does not connect

            - Check that ordinary websites open. If not, the problem is your own connection.
            - Restart the VPN client, then the laptop.
            - Hotel and train networks often block VPN. Try the hotspot of your phone.

            Still offline? Open a ticket for IT Support and add the message that the client shows.
            """),
        new(28, "IT", "Access and accounts", "agent", Published, "Reset a forgotten password",
            """
            ## You are still signed in somewhere

            Press `Ctrl + Alt + Del` and choose **Change a password**.

            ## You are locked out

            Ask your manager or a colleague to open a ticket for IT Support in your name. We call you back on the
            number in the staff directory, so make sure that it is right.

            > We never send a password by email or chat, and we never ask for yours.

            After five wrong attempts an account is locked for 15 minutes. Waiting is often the quickest way.
            """),
        new(21, "IT", "Hardware", "agent", Published, "The printer does not print",
            """
            Most printing problems are solved by one of these steps:

            1. Look at the printer's display. Paper and toner are in the cupboard next to it.
            2. Open the print queue on your computer and delete documents that are stuck.
            3. Print to another printer on the same floor.

            If the display shows a code that starts with `E`, write it into the ticket. It tells us which part to
            bring.
            """),
        new(18, "HR", "Leave", "ingrid.solberg", Published, "Request annual leave",
            """
            Ask for leave at least **two weeks** in advance, and four weeks in July, August and December.

            1. Agree on the dates with your manager.
            2. Open a ticket for Human Resources with the category *Leave*.
            3. Wait for the confirmation before you book a trip.

            Days that you have not used by 31 March expire.
            """),
        new(12, "FIN", "Expenses", "leila.haddad", Published, "Claim travel expenses",
            """
            ## What you need

            - Receipts for everything above 10 euros
            - The dates and the purpose of the trip

            ## How long it takes

            Claims that arrive by the 20th are paid with the same month's salary. Later ones are paid a month
            later.
            """),
        new(9, "OPS", "Facilities", "jonas.weber", Published, "Get a new access card",
            """
            Report a lost card **at once**, also at night. An open ticket for Operations is enough, and we block the
            card.

            You collect the new one at the reception on the ground floor. Bring something with your photo on it.
            """),
        new(3, "IT", "Software", "tomas.novak", Draft, "Install software from the company portal",
            """
            *Draft: the list of approved software is missing.*

            1. Open the company portal.
            2. Search for the program and choose **Install**.

            ## Not in the list?

            Open a ticket for IT Support and say what you need it for.
            """),
        new(2, "HR", "Onboarding", "ingrid.solberg", Draft, "The first week of a new colleague",
            """
            - Day 1: welcome, laptop, access card
            - Day 2: safety instructions
            - Day 5: first talk with the manager

            To do: ask Operations how long an access card takes.
            """),
    ];
}
