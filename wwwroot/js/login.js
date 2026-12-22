// API URL - uses the same ASP.NET Core server as the login page
const API_URL = "https://timesheet-be-efh7e8huhtade0cy.centralindia-01.azurewebsites.net/";

// HTML elements
const loginForm = document.getElementById("loginForm");
const passwordInput = document.getElementById("password");
const message = document.getElementById("message");
const loginButton = document.getElementById("loginButton");

// Show / hide password
document.getElementById("togglePassword")
    .addEventListener("click", function () {

        if (passwordInput.type === "password") {
            passwordInput.type = "text";
            this.textContent = "Hide";
        } else {
            passwordInput.type = "password";
            this.textContent = "Show";
        }
    });

// Login
loginForm.addEventListener("submit", async function (event) {

    event.preventDefault();

    const email = document.getElementById("username").value.trim();
    const password = passwordInput.value;
    const remember = document.getElementById("remember").checked;

    message.style.color = "blue";
    message.textContent = "Checking login...";

    loginButton.disabled = true;
    loginButton.textContent = "Logging in...";

    try {

        const response = await fetch(API_URL, {
            method: "POST",
            headers: {
                "Content-Type": "application/json"
            },
            body: JSON.stringify({
                email: email,
                password: password
            })
        });

        // Read response safely to avoid Unexpected end of JSON input
        const responseText = await response.text();

        let data = {};

        try {
            data = responseText ? JSON.parse(responseText) : {};
        } catch {
            throw new Error(
                "Server returned an invalid response. Check AuthController."
            );
        }

        if (!response.ok) {
            throw new Error(
                data.message || "Login failed. HTTP " + response.status
            );
        }

        // Check login response
        if (!data.token || !data.role) {
            throw new Error(
                "Login response is missing token or role."
            );
        }

        // Dashboard paths for each role
        const dashboards = {
            Admin: "/admin/index.html",
            Manager1: "/manager1/index.html",
            Manager2: "/manager2/index.html",
            Employee: "/employee/index.html"
        };

        // Use dashboard path returned by backend, with a safe fallback
        const dashboard = dashboards[data.role];

        if (!dashboard) {
            throw new Error("Unknown user role: " + data.role);
        }

        if (data.dashboard && data.dashboard !== dashboard) {
            throw new Error("Dashboard path does not match the user's role.");
        }

        // Clear previous login details
        sessionStorage.clear();

        [
            "authToken",
            "userRole",
            "userName",
            "userId"
        ].forEach(key => localStorage.removeItem(key));

        // Save login information
        const storage = remember ? localStorage : sessionStorage;

        storage.setItem("authToken", data.token);
        storage.setItem("userRole", data.role);
        storage.setItem("userName", data.fullName || "");
        storage.setItem("userId", data.userId ?? "");

        message.style.color = "green";
        message.textContent = "Login successful! Redirecting...";

        // Redirect to correct dashboard
        window.location.href = dashboard;

    } catch (error) {

        message.style.color = "red";
        message.textContent = error.message;

        loginButton.disabled = false;
        loginButton.textContent = "Login";

        console.error("Login error:", error);
    }
});

// Forgot password
document.getElementById("forgotPassword")
    .addEventListener("click", function (event) {

        event.preventDefault();

        alert(
            "Please contact your administrator to reset your password."
        );
    });
