// /Manage/Reports: draws the charts with Chart.js (wwwroot/lib/chartjs) from the JSON written in the page.
// Every chart also has a "Show as table" version in the page, so nothing is lost without JavaScript.
(function () {
    "use strict";

    var dataTag = document.getElementById("report-data");
    if (!dataTag || typeof window.Chart === "undefined") return;
    var data = JSON.parse(dataTag.textContent);

    // Site colours (site.css): ink, gold accent, greys, green, red
    var INK = "#111111", GOLD = "#b08d57", GOLD_SOFT = "rgba(176, 141, 87, 0.75)", GREY = "#c9c9c9",
        GREEN = "#1e7d4f", RED = "#c0392b", BLUE = "#2f4b8a", AMBER = "#d69a2d";

    Chart.defaults.font.family = getComputedStyle(document.body).fontFamily;
    Chart.defaults.font.size = 12;
    Chart.defaults.color = "#6b6b6b";
    Chart.defaults.plugins.legend.labels.boxWidth = 12;
    Chart.defaults.maintainAspectRatio = false;

    // 1234.5 -> "1 234.500 TND"
    function tnd(v) {
        var parts = Number(v).toFixed(3).split(".");
        return parts[0].replace(/\B(?=(\d{3})+(?!\d))/g, " ") + "." + parts[1] + " TND";
    }
    function shortTnd(v) {
        if (Math.abs(v) >= 1000) return (v / 1000).toFixed(v % 1000 === 0 ? 0 : 1) + "k";
        return String(Math.round(v));
    }
    function draw(id, config) {
        var canvas = document.getElementById(id);
        if (canvas) new Chart(canvas, config);
    }
    var gridColor = "rgba(0, 0, 0, 0.06)";

    // ---- Sales over time: revenue bars + orders line (second axis)
    draw("chart-sales", {
        data: {
            labels: data.sales.map(function (p) { return p.label; }),
            datasets: [
                { type: "bar", label: "Revenue (TND)", data: data.sales.map(function (p) { return p.revenue; }),
                  backgroundColor: GOLD_SOFT, borderRadius: 4, yAxisID: "y", order: 2 },
                { type: "line", label: "Orders", data: data.sales.map(function (p) { return p.orders; }),
                  borderColor: INK, backgroundColor: INK, borderWidth: 2, pointRadius: data.sales.length > 40 ? 0 : 3,
                  tension: 0, yAxisID: "y2", order: 1 }
            ]
        },
        options: {
            interaction: { mode: "index", intersect: false },
            scales: {
                x: { grid: { display: false }, ticks: { maxRotation: 0, autoSkip: true, maxTicksLimit: 12 } },
                y: { beginAtZero: true, grid: { color: gridColor }, ticks: { callback: shortTnd }, title: { display: true, text: "TND" } },
                y2: { beginAtZero: true, position: "right", grid: { display: false }, ticks: { precision: 0 }, title: { display: true, text: "Orders" } }
            },
            plugins: {
                tooltip: { callbacks: { label: function (c) {
                    return c.dataset.yAxisID === "y" ? " Revenue: " + tnd(c.parsed.y) : " Orders: " + c.parsed.y;
                } } }
            }
        }
    });

    // ---- Orders by status: one bar per status, coloured like the status labels
    var statusColors = { "Pending": AMBER, "Confirmed": BLUE, "Shipped": BLUE, "Delivered": GREEN, "Cancelled": RED };
    draw("chart-status", {
        type: "bar",
        data: {
            labels: data.status.map(function (s) { return s.label; }),
            datasets: [{ label: "Orders", data: data.status.map(function (s) { return s.count; }),
                backgroundColor: data.status.map(function (s) { return statusColors[s.label] || GREY; }), borderRadius: 4 }]
        },
        options: {
            plugins: { legend: { display: false },
                tooltip: { callbacks: { label: function (c) {
                    return " " + c.parsed.y + " orders · " + tnd(data.status[c.dataIndex].value);
                } } } },
            scales: { x: { grid: { display: false } }, y: { beginAtZero: true, ticks: { precision: 0 }, grid: { color: gridColor } } }
        }
    });

    // ---- Horizontal revenue bars (category, brand, city)
    function revenueBars(id, rows, countWord) {
        if (!rows.length) return;
        draw(id, {
            type: "bar",
            data: {
                labels: rows.map(function (r) { return r.label; }),
                datasets: [{ label: "Revenue (TND)", data: rows.map(function (r) { return r.value; }),
                    backgroundColor: rows.map(function (_, i) { return i === 0 ? GOLD : GOLD_SOFT; }), borderRadius: 4 }]
            },
            options: {
                indexAxis: "y",
                plugins: { legend: { display: false },
                    tooltip: { callbacks: { label: function (c) {
                        return " " + tnd(c.parsed.x) + " · " + rows[c.dataIndex].count + " " + countWord;
                    } } } },
                scales: { x: { beginAtZero: true, grid: { color: gridColor }, ticks: { callback: shortTnd } }, y: { grid: { display: false } } }
            }
        });
    }
    // Many bars: make the box taller first, so each bar stays readable
    ["chart-category", "chart-brand", "chart-city"].forEach(function (id) {
        var canvas = document.getElementById(id);
        var rows = { "chart-category": data.category, "chart-brand": data.brand, "chart-city": data.city }[id];
        if (canvas && rows.length > 6) canvas.parentElement.style.height = (rows.length * 34 + 40) + "px";
    });
    revenueBars("chart-category", data.category, "items");
    revenueBars("chart-brand", data.brand, "items");
    revenueBars("chart-city", data.city, "orders");

})();
