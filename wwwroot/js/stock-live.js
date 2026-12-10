// Live stock news (SignalR). Used on the product page and the checkout.
// Every element with data-stock-watch="id1,id2" lists the variants this page cares about.
// The server sends "stock" messages { variantId, stock, held, heldUntil } when a checkout hold starts or ends,
// an order takes the stock or a cancelled order gives it back. This file only receives them and passes them on
// as a "nicewear:stock" event on the document; shop.js decides what to show.
// Without JavaScript, or if the connection fails, the pages still work: the server checks everything again.
(function () {
    var nodes = document.querySelectorAll("[data-stock-watch]");
    if (!nodes.length || !window.signalR) return;

    var ids = [];
    nodes.forEach(function (node) {
        (node.getAttribute("data-stock-watch") || "").split(",").forEach(function (id) {
            id = id.trim();
            if (id && ids.indexOf(id) < 0) ids.push(id);
        });
    });
    if (!ids.length) return;

    var connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/stock")
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    connection.on("stock", function (message) {
        document.dispatchEvent(new CustomEvent("nicewear:stock", { detail: message }));
    });

    function watch() { return connection.invoke("Watch", ids); }
    connection.onreconnected(watch);   // groups are lost when the connection drops: join them again

    connection.start().then(watch).catch(function () { /* no live news: the server still checks on submit */ });
})();
