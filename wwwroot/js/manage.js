// Small helpers for the /Manage pages (plain JavaScript). Every page still works without it:
// the server checks everything again.
(function () {
    "use strict";

    // 1. Confirmation before a delete: <form data-confirm="Delete this?">
    document.querySelectorAll("form[data-confirm]").forEach(function (form) {
        form.addEventListener("submit", function (event) {
            if (!window.confirm(form.getAttribute("data-confirm"))) event.preventDefault();
        });
    });

    // 2. Filters of the product table apply as soon as they change (search: after a short pause)
    document.querySelectorAll("form[data-auto-submit]").forEach(function (form) {
        var timer;
        form.querySelectorAll("select, input[type=checkbox]").forEach(function (el) {
            el.addEventListener("change", function () { form.submit(); });
        });
        form.querySelectorAll("input[type=text]").forEach(function (el) {
            el.addEventListener("input", function () {
                clearTimeout(timer);
                timer = setTimeout(function () { form.submit(); }, 500);
            });
        });
    });

    // 3. Product page: show the parts for the chosen category's type (clothing / fragrance / other)
    var scope = document.querySelector("[data-type-scope]");
    var categorySelect = document.querySelector("[data-category-select]");
    if (scope && categorySelect) {
        categorySelect.addEventListener("change", function () {
            var option = categorySelect.options[categorySelect.selectedIndex];
            scope.setAttribute("data-type", (option && option.getAttribute("data-type")) || "other");
        });
    }

    // 4. Variant rows of the "New product" form
    var rowsBody = document.querySelector("[data-variant-rows]");
    var template = document.querySelector("[data-variant-template]");
    var form = document.querySelector("[data-product-form]");

    function addRow(values) {
        var html = template.innerHTML.replace(/__i__/g, String(rowsBody.children.length));
        rowsBody.insertAdjacentHTML("beforeend", html);
        var row = rowsBody.lastElementChild;
        Object.keys(values || {}).forEach(function (field) {
            var input = row.querySelector("[name$='." + field + "']");
            if (input) input.value = values[field];
        });
        return row;
    }

    // Rows that nobody filled in (no size, colour, price or SKU)
    function isBlank(row) {
        return Array.prototype.every.call(row.querySelectorAll("input"), function (input) {
            return input.type === "number" && input.name.indexOf(".Stock") > 0 ? true : !input.value;
        });
    }

    // Names must be Form.Variants[0..n] without gaps, or the server ignores what follows a gap
    function renumber() {
        Array.prototype.forEach.call(rowsBody.children, function (row, index) {
            row.querySelectorAll("input").forEach(function (input) {
                input.name = input.name.replace(/Variants\[\d+\]/, "Variants[" + index + "]");
            });
        });
    }

    if (rowsBody && template && form) {
        document.querySelector("[data-add-row]").addEventListener("click", function () {
            var row = addRow();
            row.querySelector("input").focus();
        });

        rowsBody.addEventListener("click", function (event) {
            if (!event.target.closest("[data-remove-row]")) return;
            event.target.closest("[data-variant-row]").remove();
            renumber();
        });

        // Clothing: every ticked size x every colour becomes a row (rows that already exist are kept)
        var generate = document.querySelector("[data-generate-variants]");
        if (generate) {
            generate.addEventListener("click", function () {
                var sizes = Array.prototype.map.call(document.querySelectorAll("[data-gen-size]:checked"), function (c) { return c.value; });
                sizes = sizes.concat(splitList(document.querySelector("[data-gen-other-sizes]").value));
                var colors = splitList(document.querySelector("[data-gen-colors]").value);
                if (sizes.length === 0) sizes = [""];
                if (colors.length === 0) colors = [""];
                if (sizes.length === 1 && sizes[0] === "" && colors.length === 1 && colors[0] === "") {
                    window.alert("Tick at least one size or type at least one colour.");
                    return;
                }
                // Remove empty rows first, then add the combinations that are not there yet
                Array.prototype.slice.call(rowsBody.children).forEach(function (row) { if (isBlank(row)) row.remove(); });
                renumber();
                var existing = Array.prototype.map.call(rowsBody.children, function (row) {
                    return (value(row, "Size") + "|" + value(row, "Color")).toLowerCase();
                });
                sizes.forEach(function (size) {
                    colors.forEach(function (color) {
                        var key = (size + "|" + color).toLowerCase();
                        if (existing.indexOf(key) === -1) addRow({ Size: size, Color: color });
                    });
                });
            });
        }

        // Fragrance: "+ 50 ml" adds a bottle-size row
        document.querySelectorAll("[data-add-bottle]").forEach(function (button) {
            button.addEventListener("click", function () {
                var size = button.getAttribute("data-add-bottle");
                var empty = Array.prototype.filter.call(rowsBody.children, isBlank)[0];
                var row = empty || addRow();
                row.querySelector("[name$='.Size']").value = size;
                var price = row.querySelector("[name$='.Price']");
                if (price) price.focus();
            });
        });

        form.addEventListener("submit", renumber);
    }

    function value(row, field) {
        var input = row.querySelector("[name$='." + field + "']");
        return input ? input.value.trim() : "";
    }

    function splitList(text) {
        return (text || "").split(",").map(function (s) { return s.trim(); }).filter(Boolean);
    }

    // 5. Photos chosen before uploading: preview, remove one, choose the main one, add more.
    //    The browser keeps the chosen files in the input; this rebuilds that list (DataTransfer)
    //    so that removed files are not sent and the main photo is sent FIRST (the server makes
    //    the first photo of a new product its main photo). Wrong files block the form with a message.
    var MAX_FILES = 10, MAX_BYTES = 5 * 1024 * 1024;
    var OK_TYPES = ["image/jpeg", "image/png", "image/webp"];

    document.querySelectorAll("[data-photo-input]").forEach(function (input) {
        var form = input.closest("form");
        var preview = form.querySelector("[data-photo-preview]");
        if (!preview) return;
        var canChooseMain = !!input.closest("[data-product-form]");   // new product only
        var limit = parseInt(input.getAttribute("data-max-files") || MAX_FILES, 10);
        var files = [];

        function problem(file) {
            if (OK_TYPES.indexOf(file.type) === -1) return "Not a JPG, PNG or WebP image";
            if (file.size > MAX_BYTES) return "Too big (max 5 MB)";
            return null;
        }

        // Put the kept files back into the input, main photo first
        function sync() {
            if (typeof DataTransfer === "undefined") return;
            var dt = new DataTransfer();
            files.forEach(function (f) { dt.items.add(f); });
            input.files = dt.files;
        }

        function render() {
            preview.innerHTML = "";
            files.forEach(function (file, index) {
                var item = document.createElement("figure");
                var error = problem(file);
                item.className = "preview-item" + (error ? " is-error" : "") + (canChooseMain && index === 0 ? " is-main" : "");

                var img = document.createElement("img");
                img.alt = "";
                img.src = URL.createObjectURL(file);
                item.appendChild(img);

                var remove = document.createElement("button");
                remove.type = "button";
                remove.className = "preview-remove";
                remove.setAttribute("aria-label", "Remove " + file.name);
                remove.textContent = "\u2715";
                remove.addEventListener("click", function () {
                    files.splice(index, 1);
                    sync(); render();
                });
                item.appendChild(remove);

                var caption = document.createElement("figcaption");
                if (error) {
                    caption.textContent = error;
                } else if (canChooseMain && index === 0) {
                    caption.textContent = "\u2605 Main photo";
                } else if (canChooseMain) {
                    var makeMain = document.createElement("button");
                    makeMain.type = "button";
                    makeMain.className = "preview-main";
                    makeMain.textContent = "Make main";
                    makeMain.addEventListener("click", function () {
                        files.unshift(files.splice(index, 1)[0]);
                        sync(); render();
                    });
                    caption.appendChild(makeMain);
                } else {
                    caption.textContent = file.name;
                }
                item.appendChild(caption);
                preview.appendChild(item);
            });

            var note = form.querySelector("[data-photo-note]");
            if (note) note.textContent = files.length === 0 ? "" :
                files.length + " photo" + (files.length > 1 ? "s" : "") + " chosen" + (files.length > limit ? " (max " + limit + ")" : "");
        }

        // Choosing again ADDS to the photos already chosen (same file twice is ignored)
        input.addEventListener("change", function () {
            Array.prototype.forEach.call(input.files, function (f) {
                var dup = files.some(function (k) { return k.name === f.name && k.size === f.size && k.lastModified === f.lastModified; });
                if (!dup) files.push(f);
            });
            sync(); render();
        });

        // Stop the form before sending when a photo is wrong (the server checks again anyway)
        form.addEventListener("submit", function (event) {
            var message = null;
            if (files.length > limit) message = "You chose " + files.length + " photos; the limit is " + limit + ". Remove some.";
            else if (files.some(problem)) message = "Remove the photos marked in red (wrong type or larger than 5 MB) before saving.";
            var box = form.querySelector("[data-photo-error]");
            if (box) { box.textContent = message || ""; box.hidden = !message; }
            if (message) {
                event.preventDefault();
                event.stopImmediatePropagation();
                preview.scrollIntoView({ behavior: "smooth", block: "center" });
            }
        }, true);
    });
})();
