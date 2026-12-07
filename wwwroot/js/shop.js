// Shop pages (plain JavaScript). Every page still works without it: filters have an "Apply" button,
// the product page has a plain list of options, and the cart has "Update" buttons.
(function () {
    "use strict";

    // 1. Shop filters: apply as soon as something changes (prices: when the box is left)
    var filters = document.querySelector("form[data-shop-filters]");
    // On a phone the panel starts closed so the products show first (it stays open when filters are in use)
    var panel = filters && filters.querySelector("details.filters-panel");
    if (panel && window.matchMedia("(max-width: 900px)").matches && panel.getAttribute("data-has-filters") !== "1") {
        panel.open = false;
    }
    if (filters) {
        filters.querySelectorAll("input[type=checkbox]").forEach(function (box) {
            box.addEventListener("change", function () { filters.submit(); });
        });
        filters.querySelectorAll("input[type=number]").forEach(function (box) {
            box.addEventListener("change", function () { filters.submit(); });
        });
    }
    // 1b. Long filter lists: fold after a few options ("Show 5 more"), and a box to find an option by name
    document.querySelectorAll("fieldset[data-collapsible='1']").forEach(function (group) {
        var button = group.querySelector("[data-show-more]");
        group.classList.add("is-collapsed");
        if (button) {
            button.hidden = false;
            button.addEventListener("click", function () {
                group.classList.remove("is-collapsed");
                button.hidden = true;
            });
        }
    });
    document.querySelectorAll("[data-option-search]").forEach(function (box) {
        var group = box.closest("fieldset");
        var button = group.querySelector("[data-show-more]");
        box.addEventListener("keydown", function (e) { if (e.key === "Enter") e.preventDefault(); });
        box.addEventListener("input", function () {
            var text = box.value.trim().toLowerCase();
            group.classList.toggle("is-searching", text !== "");
            if (button) button.hidden = text !== "" || !group.classList.contains("is-collapsed");
            group.querySelectorAll(".filter-option").forEach(function (option) {
                var label = option.getAttribute("data-label") || "";
                option.classList.toggle("no-match", text !== "" && label.indexOf(text) === -1);
            });
        });
    });

    document.querySelectorAll("select[data-auto-submit-select]").forEach(function (select) {
        select.addEventListener("change", function () { if (select.form) select.form.submit(); });
    });

    // 2. Product gallery: clicking a thumbnail shows that photo
    document.querySelectorAll("[data-gallery]").forEach(function (gallery) {
        var main = gallery.querySelector("[data-gallery-main]");
        gallery.querySelectorAll("[data-gallery-thumb]").forEach(function (thumb) {
            thumb.addEventListener("click", function () {
                main.src = thumb.getAttribute("data-gallery-thumb");
                gallery.querySelectorAll(".thumb-btn").forEach(function (t) { t.classList.remove("is-active"); });
                thumb.classList.add("is-active");
            });
        });
    });

    // 3. Quantity - / + buttons (product page and cart). In the cart, a change saves after a short pause.
    document.querySelectorAll("[data-qty]").forEach(function (box) {
        var input = box.querySelector("input");
        var form = box.closest("form[data-qty-form]");
        var timer;
        function changed() {
            if (!form) return;
            clearTimeout(timer);
            timer = setTimeout(function () { form.submit(); }, 450);
        }
        box.querySelectorAll("[data-qty-step]").forEach(function (button) {
            button.addEventListener("click", function () {
                var min = parseInt(input.min || "0", 10), max = parseInt(input.max || "99", 10);
                var value = (parseInt(input.value, 10) || 0) + parseInt(button.getAttribute("data-qty-step"), 10);
                input.value = String(Math.max(min, Math.min(max, value)));
                changed();
            });
        });
        input.addEventListener("change", changed);
    });

    // 4. Product page: choose the size / colour / bottle with buttons instead of the plain list
    var buy = document.querySelector("form[data-buy-form]");
    var select = buy && buy.querySelector("[data-variant-select]");
    if (buy && select) {
        var variants = JSON.parse(buy.getAttribute("data-variants") || "[]");
        var groups = { size: buy.querySelector("[data-option-group=size]"), color: buy.querySelector("[data-option-group=color]") };
        var dims = Object.keys(groups).filter(function (d) { return groups[d]; });
        var state = { size: "", color: "" };
        var priceBox = document.querySelector("[data-price]");
        var stockMsg = buy.querySelector("[data-stock-msg]");
        var addBtn = buy.querySelector("[data-add-btn]");
        var qty = buy.querySelector("input[name=quantity]");
        var initialPrice = priceBox ? priceBox.innerHTML : "";

        if (dims.length > 0) {
            buy.querySelector("[data-variant-select-field]").hidden = true;
            dims.forEach(function (d) { groups[d].hidden = false; });

            // Bottles (only one choice, prices differ): show each bottle's price on its button
            var prices = variants.map(function (v) { return v.price; });
            if (dims.length === 1 && prices.some(function (p) { return p !== prices[0]; })) {
                groups[dims[0]].querySelectorAll("[data-option]").forEach(function (b) {
                    var v = variants.filter(function (x) { return x[dims[0]] === b.getAttribute("data-value"); })[0];
                    if (v) b.insertAdjacentHTML("beforeend", "<small>" + v.price + "</small>");
                });
            }

            // A choice with a single value is chosen already
            dims.forEach(function (d) {
                var values = groups[d].querySelectorAll("[data-option]");
                if (values.length === 1) state[d] = values[0].getAttribute("data-value");
            });

            buy.querySelectorAll("[data-option]").forEach(function (button) {
                button.addEventListener("click", function () {
                    var d = button.getAttribute("data-option"), value = button.getAttribute("data-value");
                    state[d] = state[d] === value && groups[d].querySelectorAll("[data-option]").length > 1 ? "" : value;
                    update();
                });
            });
            update();
        }

        function matches(v, ignore) {
            return dims.every(function (d) { return d === ignore || !state[d] || v[d] === state[d]; });
        }

        function update() {
            // Buttons: chosen, and crossed out when that choice has no stock with the other choices made
            dims.forEach(function (d) {
                groups[d].querySelectorAll("[data-option]").forEach(function (b) {
                    var value = b.getAttribute("data-value");
                    var options = variants.filter(function (v) { return v[d] === value && matches(v, d); });
                    b.classList.toggle("is-selected", state[d] === value);
                    b.classList.toggle("is-out", !options.some(function (v) { return v.stock > 0; }));
                });
                var chosen = buy.querySelector("[data-chosen=" + d + "]");
                if (chosen) chosen.textContent = state[d] ? "\u00b7 " + state[d] : "";
            });

            var complete = dims.every(function (d) { return state[d]; });
            var variant = complete ? variants.filter(function (v) { return matches(v); })[0] : null;
            select.value = variant ? variant.id : "";

            if (priceBox) priceBox.innerHTML = variant ? variant.price : initialPrice;
            if (!complete) {
                var missing = dims.filter(function (d) { return !state[d]; })[0];
                stockMsg.textContent = "Choose a " + (missing === "color" ? "colour" : (buy.getAttribute("data-type") === "fragrance" ? "bottle size" : "size"));
                stockMsg.className = "stock-msg";
                addBtn.disabled = true;
            } else if (!variant) {
                stockMsg.textContent = "Not available in this combination";
                stockMsg.className = "stock-msg stock-out";
                addBtn.disabled = true;
            } else {
                stockMsg.textContent = variant.stock === 0 ? "Out of stock" : variant.stock <= 5 ? "Only " + variant.stock + " left" : "In stock";
                stockMsg.className = "stock-msg " + (variant.stock === 0 ? "stock-out" : variant.stock <= 5 ? "stock-low" : "stock-ok");
                addBtn.disabled = variant.stock === 0;
                if (qty) {
                    qty.max = String(Math.max(1, Math.min(99, variant.stock)));
                    if (parseInt(qty.value, 10) > variant.stock) qty.value = String(Math.max(1, variant.stock));
                }
            }
        }
    }
    // 6. Checkout: the new-address fields open only when "A new address" is chosen;
    //    the card choice shows the euro amount and changes the button text
    var checkout = document.querySelector("form[data-checkout]");
    if (checkout) {
        var newAddress = checkout.querySelector("[data-new-address]");
        var newChoice = checkout.querySelector("[data-new-choice]");
        var cardNote = checkout.querySelector("[data-card-note]");
        var cardChoice = checkout.querySelector("[data-card-choice]");
        var submit = checkout.querySelector("button[type=submit]");
        var showAddress = function () { if (newAddress && newChoice) newAddress.hidden = !newChoice.checked; };
        var showPayment = function () {
            var card = !!(cardChoice && cardChoice.checked);
            if (cardNote) cardNote.hidden = !card;
            if (submit && !submit.classList.contains("is-loading")) {
                submit.textContent = submit.getAttribute(card ? "data-place-label-card" : "data-place-label-cash");
            }
        };
        checkout.querySelectorAll("[data-address-choice]").forEach(function (r) { r.addEventListener("change", showAddress); });
        checkout.querySelectorAll("[data-pay-choice]").forEach(function (r) { r.addEventListener("change", showPayment); });
        showAddress();
        showPayment();
    }
})();
