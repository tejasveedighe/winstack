const form = document.querySelector("form");
const { username, password } = form.elements;
const submit = form.querySelector("button");
const passwordHint = document.getElementById("password-help").textContent;
const touched = new Set();

function usernameError() {
    const name = username.value.trim();
    if (!name) return "Enter your username.";
    if (/[^a-zA-Z0-9._@+-]/.test(name))
        return "Use letters A–Z, numbers, periods, underscores, @, + or hyphens.";
    return "";
}

function passwordError() {
    const value = password.value;
    if (!value) return "Enter your password.";
    if (password.minLength < 1) return "";

    const missing = [];
    if (value.length < password.minLength) missing.push("at least " + password.minLength + " characters");
    if (!/[A-Z]/.test(value)) missing.push("an uppercase letter");
    if (!/[a-z]/.test(value)) missing.push("a lowercase letter");
    if (!/[0-9]/.test(value)) missing.push("a number");
    if (!/[^a-zA-Z0-9]/.test(value)) missing.push("a symbol");
    return missing.length ? "Include " + new Intl.ListFormat("en").format(missing) + "." : "";
}

function showError(field, error, hint = "") {
    const help = document.getElementById(field.name + "-help");
    const invalid = touched.has(field) && !!error;
    field.setAttribute("aria-invalid", String(invalid));
    help.classList.toggle("invalid", invalid);
    const message = invalid ? error : hint;
    if (help.textContent !== message) help.textContent = message;
}

function validate() {
    const nameError = usernameError();
    const secretError = passwordError();
    showError(username, nameError);
    showError(password, secretError, passwordHint);
    submit.disabled = !!(nameError || secretError);
}

for (const field of [username, password]) {
    for (const event of ["input", "blur"]) {
        field.addEventListener(event, () => {
            touched.add(field);
            validate();
        });
    }
}

form.addEventListener("submit", event => {
    if (submit.disabled) event.preventDefault();
    else submit.disabled = true;
});
window.addEventListener("pageshow", validate);
validate();
