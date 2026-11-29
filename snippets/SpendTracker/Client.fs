namespace SpendTracker

open WebSharper
open WebSharper.JavaScript
open WebSharper.UI
open WebSharper.UI.Html
open WebSharper.UI.Client
open WebSharper.UI.Templating
open WebSharper.ChartJs

[<JavaScript>]
type Expense =
    {
        Id: int
        Description: string
        Category: string
        Amount: float
    }

/// The live demo on docs.websharper.com runs without a server, so this module
/// stands in for the [<Rpc>] functions of the guide's Remoting.fs: same names,
/// same signatures, but the data lives in the browser.
[<JavaScript>]
module Server =

    let private store =
        ResizeArray [
            { Id = 1; Description = "Groceries"; Category = "Food"; Amount = 54.20 }
            { Id = 2; Description = "Train pass"; Category = "Transport"; Amount = 32.00 }
            { Id = 3; Description = "Cinema"; Category = "Fun"; Amount = 18.50 }
            { Id = 4; Description = "Electricity"; Category = "Housing"; Amount = 64.90 }
            { Id = 5; Description = "Lunch with Sam"; Category = "Food"; Amount = 12.80 }
        ]
    let mutable private lastId = 5

    let GetExpenses () : Async<Expense[]> =
        async { return store.ToArray() }

    let AddExpense (description: string) (category: string) (amount: float) : Async<Expense> =
        async {
            lastId <- lastId + 1
            let expense = { Id = lastId; Description = description; Category = category; Amount = amount }
            store.Add expense
            return expense
        }

    let DeleteExpense (id: int) : Async<unit> =
        async { store.RemoveAll(fun e -> e.Id = id) |> ignore }

[<JavaScript>]
module Templates =

    type MainTemplate = Template<"wwwroot/index.html", ClientLoad.FromDocument>

// <FUMADOCS BEGIN>
[<JavaScript>]
module Charts =

    /// The colour of each category, matching the pills in Main.html.
    let ColorOf category =
        match category with
        | "Food" -> "#36b9ff"
        | "Transport" -> "#ff7a59"
        | "Housing" -> "#8b5cf6"
        | "Fun" -> "#ffb020"
        | _ -> "#6b7385"

    /// A doughnut chart of the total spend per category, kept in sync with `expenses`.
    let ByCategory (expenses: View<seq<Expense>>) =
        let dataSet = DoughnutChartDataSet(Label = "Spend", BorderWidth = 2, HoverOffset = 6)
        let data = ChartData(Datasets = [| dataSet |])
        let options =
            PieDoughnutChartOptions(
                MaintainAspectRatio = false,
                Cutout = "68%",
                Plugins = Plugin(
                    Legend = LegendConfig(
                        Position = PositionString.Bottom,
                        Labels = LabelConfig(UsePointStyle = true, Padding = 16)
                    )
                )
            )
        div [attr.style "height: 300px"] [
            canvas [
                on.afterRender (fun el ->
                    let chart = Chart(el, ChartCreate(data, options, Type = ChartType.Doughnut))
                    expenses
                    |> View.Sink (fun xs ->
                        let totals =
                            xs
                            |> Seq.groupBy (fun e -> e.Category)
                            |> Seq.map (fun (category, es) -> category, Seq.sumBy (fun e -> e.Amount) es)
                            |> Array.ofSeq
                        data.Labels <- Array.map fst totals
                        dataSet.Data <- Array.map snd totals
                        dataSet.BackgroundColor <- Union2Of2 (Array.map (fst >> ColorOf) totals)
                        chart.Update()))
            ] []
        ]

[<JavaScript>]
module Client =

    let Main () =
        // The expenses shown on the page, keyed by Id.
        let expenses = ListModel.Create (fun (e: Expense) -> e.Id) []
        async {
            let! xs = Server.GetExpenses()
            expenses.Set xs
        }
        |> Async.StartImmediate

        // Recomputed every time the list changes.
        let total =
            expenses.View
            |> View.Map (fun xs -> xs |> Seq.sumBy (fun e -> e.Amount) |> sprintf "%.2f")
        let count =
            expenses.View |> View.Map (Seq.length >> string)
        let topCategory =
            expenses.View
            |> View.Map (fun xs ->
                if Seq.isEmpty xs then "–"
                else
                    xs
                    |> Seq.groupBy (fun e -> e.Category)
                    |> Seq.maxBy (fun (_, es) -> Seq.sumBy (fun e -> e.Amount) es)
                    |> fst)

        // The form fields.
        let description = Var.Create ""
        let category = Var.Create "Food"
        let amount = Var.Create ""
        let canAdd =
            View.Map2 (fun (d: string) (a: string) ->
                d.Trim() <> "" && (match System.Double.TryParse a with | true, v -> v > 0.0 | _ -> false))
                description.View amount.View

        Templates.MainTemplate.ExpenseForm()
            .Description(description)
            .Category(category)
            .Amount(amount)
            .AddAttr(Attr.DynamicPred "disabled" (View.Map not canAdd) (View.Const "disabled"))
            .OnAdd(fun _ ->
                async {
                    let! expense =
                        Server.AddExpense description.Value category.Value (float amount.Value)
                    expenses.Add expense
                    description.Value <- ""
                    amount.Value <- ""
                }
                |> Async.StartImmediate)
            .Rows(
                expenses.View
                |> Doc.BindSeqCached (fun expense ->
                    Templates.MainTemplate.Row()
                        .Description(expense.Description)
                        .Category(expense.Category)
                        .Amount(sprintf "%.2f" expense.Amount)
                        .OnDelete(fun _ ->
                            async {
                                do! Server.DeleteExpense expense.Id
                                expenses.RemoveByKey expense.Id
                            }
                            |> Async.StartImmediate)
                        .Doc()))
            .Total(total)
            .Count(count)
            .TopCategory(topCategory)
            .Chart(Charts.ByCategory expenses.View)
            .Doc()
// <FUMADOCS END>

    [<SPAEntryPoint>]
    let Run () =
        Main () |> Doc.RunById "main"
