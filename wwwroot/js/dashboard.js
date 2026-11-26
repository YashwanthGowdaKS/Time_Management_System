
// Get saved login information
const token =
    sessionStorage.getItem("authToken") ||
    localStorage.getItem("authToken");

const role =
    sessionStorage.getItem("userRole") ||
    localStorage.getItem("userRole");

// Get current dashboard folder
const pathParts = window.location.pathname
    .toLowerCase()
    .split("/")
    .filter(Boolean);

const currentFolder = pathParts.length >= 2
    ? pathParts[pathParts.length - 2]
    : pathParts[0];

// Allowed roles
const allowedRoles = {
    admin: "Admin",
    manager1: "Manager1",
    manager2: "Manager2",
    employee: "Employee"
};

// Check login
if (!token) {

    window.location.href = "/login.html";

}

// Check role access
else if (
    allowedRoles[currentFolder] &&
    allowedRoles[currentFolder] !== role
) {

    alert("You are not authorized to access this dashboard.");
    window.location.href = "/login.html";

}

// Logout
function logout() {

    sessionStorage.removeItem("authToken");
    sessionStorage.removeItem("userRole");
    sessionStorage.removeItem("userName");
    sessionStorage.removeItem("userId");

    localStorage.removeItem("authToken");
    localStorage.removeItem("userRole");
    localStorage.removeItem("userName");
    localStorage.removeItem("userId");

    window.location.href = "/login.html";
}
