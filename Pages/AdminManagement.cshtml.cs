using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using BCrypt.Net;
namespace DatabaseProj.mowasLa.Pages
{
    public class AdminManagementModel : PageModel
    {
        private readonly IConfiguration _configuration;

        public string AdminName { get; set; }
        public List<AdminInfo> AllAdmins { get; set; } = new();

        [BindProperty]
        public string NewAdminName { get; set; }

        [BindProperty]
        public string NewAdminEmail { get; set; }

        [BindProperty]
        public string NewAdminPassword { get; set; }

        [BindProperty]
        public string ConfirmAdminPassword { get; set; }

        [BindProperty]
        public string CurrentPassword { get; set; }

        [BindProperty]
        public string NewPassword { get; set; }

        [BindProperty]
        public string ConfirmNewPassword { get; set; }

        [TempData]
        public string ErrorMessage { get; set; }

        [TempData]
        public string SuccessMessage { get; set; }

        public AdminManagementModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public IActionResult OnGet()
        {
            // Check if user is admin
            if (HttpContext.Session.GetString("UserType") != "Admin")
            {
                return RedirectToPage("/Index");
            }

            AdminName = HttpContext.Session.GetString("UserName") ?? "Admin";
            LoadAllAdmins();
            return Page();
        }

        private void LoadAllAdmins()
        {
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    
                    string query = @"
                        SELECT 
                            a.admin_id, 
                            a.name, 
                            a.email, 
                            ISNULL(a.created_by, 0) as created_by,
                            ISNULL(a.created_at, GETDATE()) as created_at, 
                            ISNULL(a.is_active, 1) as is_active,
                            ISNULL(creator.name, 'System') as created_by_name
                        FROM Admin a
                        LEFT JOIN Admin creator ON a.created_by = creator.admin_id
                        ORDER BY a.admin_id";

                    using (SqlCommand cmd = new SqlCommand(query, conn))
                    {
                        using (SqlDataReader reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                try
                                {
                                    AllAdmins.Add(new AdminInfo
                                    {
                                        AdminId = reader.GetInt32(0),
                                        Name = reader.GetString(1),
                                        Email = reader.GetString(2),
                                        CreatedByName = reader.GetString(6),
                                        CreatedAt = reader.GetDateTime(4),
                                        IsActive = reader.GetBoolean(5)
                                    });
                                }
                                catch (Exception ex)
                                {
                                    Console.Error.WriteLine($"Error reading admin row: {ex.Message}");
                                }
                            }
                        }
                    }

                    Console.WriteLine($"Loaded {AllAdmins.Count} admins"); // Debug
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Load Admins Error: {ex.Message}");
                Console.Error.WriteLine($"Stack: {ex.StackTrace}");
                TempData["ErrorMessage"] = $"Error loading admins: {ex.Message}";
            }
        }

        public IActionResult OnPostCreateAdmin()
        {
            if (HttpContext.Session.GetString("UserType") != "Admin")
                return RedirectToPage("/Index");

            // Validate inputs
            if (string.IsNullOrEmpty(NewAdminName) || string.IsNullOrEmpty(NewAdminEmail) ||
                string.IsNullOrEmpty(NewAdminPassword))
            {
                ErrorMessage = "Please fill all fields";
                return RedirectToPage();
            }

            if (NewAdminPassword != ConfirmAdminPassword)
            {
                ErrorMessage = "Passwords do not match";
                return RedirectToPage();
            }

            if (NewAdminPassword.Length < 6)
            {
                ErrorMessage = "Password must be at least 6 characters";
                return RedirectToPage();
            }

            int currentAdminId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Check if email already exists
                    string checkQuery = "SELECT COUNT(*) FROM Admin WHERE email = @Email";
                    using (SqlCommand cmd = new SqlCommand(checkQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@Email", NewAdminEmail);
                        int count = (int)cmd.ExecuteScalar();
                        if (count > 0)
                        {
                            ErrorMessage = "Email already exists";
                            return RedirectToPage();
                        }
                    }

                    // Insert new admin
                    string insertQuery = @"
                        INSERT INTO Admin (name, email, password_hash, created_by, created_at, is_active)
                        VALUES (@Name, @Email, @Password, @CreatedBy, @CreatedAt, 1)";

                    using (SqlCommand cmd = new SqlCommand(insertQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@Name", NewAdminName);
                        cmd.Parameters.AddWithValue("@Email", NewAdminEmail);
                        string hashedPassword = BCrypt.Net.BCrypt.HashPassword(NewAdminPassword);
                        cmd.Parameters.AddWithValue("@Password", hashedPassword);
                        cmd.Parameters.AddWithValue("@CreatedBy", currentAdminId);
                        cmd.Parameters.AddWithValue("@CreatedAt", DateTime.Now);
                        cmd.ExecuteNonQuery();
                    }

                    SuccessMessage = $"Admin '{NewAdminName}' created successfully!";
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error creating admin: {ex.Message}";
            }

            return RedirectToPage();
        }

        public IActionResult OnPostChangePassword()
        {
            if (HttpContext.Session.GetString("UserType") != "Admin")
                return RedirectToPage("/Index");

            // Validate inputs
            if (string.IsNullOrEmpty(CurrentPassword) || string.IsNullOrEmpty(NewPassword))
            {
                ErrorMessage = "Please fill all fields";
                return RedirectToPage();
            }

            if (NewPassword != ConfirmNewPassword)
            {
                ErrorMessage = "New passwords do not match";
                return RedirectToPage();
            }

            if (NewPassword.Length < 6)
            {
                ErrorMessage = "Password must be at least 6 characters";
                return RedirectToPage();
            }

            int adminId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Verify current password
                    string verifyQuery = "SELECT password_hash FROM Admin WHERE admin_id = @AdminId";
                    string storedPassword = null;

                    using (SqlCommand cmd = new SqlCommand(verifyQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@AdminId", adminId);
                        var result = cmd.ExecuteScalar();
                        if (result != null)
                            storedPassword = result.ToString();
                    }

                    if (!BCrypt.Net.BCrypt.Verify(CurrentPassword, storedPassword))
                    {
                        ErrorMessage = "Current password is incorrect";
                        return RedirectToPage();
                    }

                    // Update password
                    string updateQuery = "UPDATE Admin SET password_hash = @NewPassword WHERE admin_id = @AdminId";
                    using (SqlCommand cmd = new SqlCommand(updateQuery, conn))
                    {
                        string hashedNewPassword = BCrypt.Net.BCrypt.HashPassword(NewPassword);
                        cmd.Parameters.AddWithValue("@NewPassword", hashedNewPassword);
                        cmd.Parameters.AddWithValue("@AdminId", adminId);
                        cmd.ExecuteNonQuery();
                    }

                    SuccessMessage = "Password changed successfully!";
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error changing password: {ex.Message}";
            }

            return RedirectToPage();
        }

        public IActionResult OnPostLogout()
        {
            HttpContext.Session.Clear();
            return RedirectToPage("/Index");
        }
    }

    public class AdminInfo
    {
        public int AdminId { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string CreatedByName { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; }
    }
}