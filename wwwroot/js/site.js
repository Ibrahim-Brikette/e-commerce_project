// Small helpers for the pages (plain JavaScript; jQuery Validation is used only for the form rules).
(function () {
    "use strict";

    // 1. Show / Hide password buttons: <button data-toggle-password> next to the input
    document.querySelectorAll("[data-toggle-password]").forEach(function (button) {
        button.addEventListener("click", function () {
            var input = button.parentElement.querySelector("input");
            var show = input.type === "password";
            input.type = show ? "text" : "password";
            button.textContent = show ? "Hide" : "Show";
            button.setAttribute("aria-label", show ? "Hide password" : "Show password");
            input.focus();
        });
    });

    // 2. Live password checklist: <input data-password-rules="#list-id"> ticks the rules as you type
    var rules = {
        length: function (v) { return v.length >= 8; },
        upper: function (v) { return /[A-Z]/.test(v); },
        lower: function (v) { return /[a-z]/.test(v); },
        digit: function (v) { return /[0-9]/.test(v); },
        symbol: function (v) { return /[^A-Za-z0-9]/.test(v); }
    };
    document.querySelectorAll("[data-password-rules]").forEach(function (input) {
        var list = document.querySelector(input.getAttribute("data-password-rules"));
        if (!list) return;
        var update = function () {
            list.querySelectorAll("[data-rule]").forEach(function (item) {
                var check = rules[item.getAttribute("data-rule")];
                item.classList.toggle("ok", !!check && check(input.value));
            });
        };
        input.addEventListener("input", update);
        update();
    });

    // 3. Checkbox that must be ticked ([MustBeTrue] in the view models) for jQuery Validation.
    //    This file runs before jQuery's "page ready", so the rule exists when the forms are parsed.
    if (window.jQuery && jQuery.validator && jQuery.validator.unobtrusive) {
        jQuery.validator.addMethod("mustbetrue", function (value, element) { return element.checked; });
        jQuery.validator.unobtrusive.adapters.addBool("mustbetrue");
    }

    // 3b. Ask before an action that cannot be undone: <form data-confirm="Cancel this order?">
    //     (registered before the loading state below, so a "No" leaves the button as it was)
    document.querySelectorAll("form[data-confirm]").forEach(function (form) {
        form.addEventListener("submit", function (event) {
            var message = form.getAttribute("data-confirm");
            if (message && !window.confirm(message)) event.preventDefault();
        });
    });

    // 4. Loading state: when a valid form is sent, disable its button so it is not clicked twice
    document.querySelectorAll("form[data-loading-text]").forEach(function (form) {
        form.addEventListener("submit", function (event) {
            if (event.defaultPrevented) return;
            if (window.jQuery && jQuery(form).data("validator") && !jQuery(form).valid()) return;
            var button = form.querySelector("button[type=submit]");
            if (!button) return;
            button.classList.add("is-loading");
            button.setAttribute("aria-disabled", "true");
            button.textContent = form.getAttribute("data-loading-text");
            // Stops a second click without disabling the button before the browser sends the form
            form.addEventListener("submit", function (e) { e.preventDefault(); }, { once: true });
        });
    });
})();

// Login page: countdown while the account is locked after too many failed attempts.
// The button stays off until the unlock time, then the box turns green. The server checks the lock again anyway.
(function () {
    "use strict";
    var box = document.querySelector("[data-lockout]");
    if (!box) return;
    var until = Date.parse(box.getAttribute("data-until") || "");
    var left = box.querySelector("[data-lockout-left]");
    var form = box.closest("form");
    var button = form ? form.querySelector("button[type=submit]") : null;
    if (!until || !left) return;

    function tick() {
        var ms = until - Date.now();
        if (ms > 0) {
            var s = Math.ceil(ms / 1000);
            left.textContent = Math.floor(s / 60) + ":" + ("0" + (s % 60)).slice(-2);
            return;
        }
        clearInterval(timer);
        box.className = "alert alert-success lockout";
        box.textContent = "Your account is unlocked. You can log in again now.";
        if (button) button.disabled = false;
    }
    var timer = setInterval(tick, 1000);
    tick();
})();
