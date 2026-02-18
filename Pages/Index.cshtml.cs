using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using BCrypt.Net;
namespace DatabaseProj.mowasLa.Pages
{
    public class IndexModel : PageModel
    {
        private readonly IConfiguration _configuration;

        [BindProperty]
        public string Email { get; set; }

        [BindProperty]
        public string Phone { get; set; }

        [BindProperty]
        public string Name { get; set; }

        [BindProperty]
        public string Password { get; set; }  // NEW: Add password field

        [BindProperty]
        public string UserType { get; set; }
        [BindProperty]
        public string ConfirmPassword { get; set; }

        [TempData]
        public string ErrorMessage { get; set; }

        [TempData]
        public string SuccessMessage { get; set; }

        public IndexModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public void OnGet()
        {
        }

        public IActionResult OnPostLogin()
        {
            // Validate password is provided
            if (string.IsNullOrEmpty(Password))
            {
                ErrorMessage = "Please enter your password";
                return Page();
            }

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // ===== TRY DRIVER LOGIN (by Name + Password) =====
                    if (!string.IsNullOrEmpty(Name))
                    {
                        string driverQuery = "SELECT driver_id, name, phone, rating, password_hash FROM Driver WHERE name = @Name";
                        using (SqlCommand cmd = new SqlCommand(driverQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Name", Name);
                            using (SqlDataReader reader = cmd.ExecuteReader())
                            {
                                if (reader.Read())
                                {
                                    string storedPassword = reader.GetString(4);  // password_hash column

                                    // Check if password matches
                                    if (VerifyPassword(Password, storedPassword))
                                    {
                                        int driverId = reader.GetInt32(0);
                                        string driverName = reader.GetString(1);
                                        string driverPhone = reader.GetString(2);
                                        double rating = reader.GetDouble(3);

                                        HttpContext.Session.SetInt32("UserId", driverId);
                                        HttpContext.Session.SetString("UserName", driverName);
                                        HttpContext.Session.SetString("UserPhone", driverPhone);
                                        HttpContext.Session.SetString("UserType", "Driver");
                                        HttpContext.Session.SetString("UserRating", rating.ToString());

                                        SuccessMessage = "Login successful! Welcome Driver " + driverName;
                                        return RedirectToPage("/Dashboard");
                                    }
                                    else
                                    {
                                        // Driver found but wrong password
                                        ErrorMessage = "Invalid password for driver";
                                        return Page();
                                    }
                                }
                            }
                        }
                    }

                    // ===== TRY PASSENGER LOGIN (by Email + Password) =====
                    if (!string.IsNullOrEmpty(Email))
                    {
                        string passengerQuery = "SELECT passenger_id, name, email, phone, wallet_id, password_hash FROM Passenger WHERE email = @Email";
                        using (SqlCommand cmd = new SqlCommand(passengerQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Email", Email);
                            using (SqlDataReader reader = cmd.ExecuteReader())
                            {
                                if (reader.Read())
                                {
                                    string storedPassword = reader.GetString(5);  // password_hash column

                                    // Check if password matches
                                    if (VerifyPassword(Password, storedPassword))
                                    {
                                        int passengerId = reader.GetInt32(0);
                                        string passengerName = reader.GetString(1);
                                        string passengerEmail = reader.GetString(2);
                                        int walletId = reader.GetInt32(4);

                                        HttpContext.Session.SetInt32("UserId", passengerId);
                                        HttpContext.Session.SetString("UserName", passengerName);
                                        HttpContext.Session.SetString("UserEmail", passengerEmail);
                                        HttpContext.Session.SetString("UserType", "Passenger");
                                        HttpContext.Session.SetInt32("WalletId", walletId);

                                        SuccessMessage = "Login successful! Welcome " + passengerName;
                                        return RedirectToPage("/Dashboard");
                                    }
                                    else
                                    {
                                        // Passenger found but wrong password
                                        ErrorMessage = "Invalid password for passenger";
                                        return Page();
                                    }
                                }
                            }
                        }

                        // If not found as Passenger, try Admin
                        string adminQuery = "SELECT admin_id, name, email, password_hash FROM Admin WHERE email = @Email";
                        using (SqlCommand cmd = new SqlCommand(adminQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Email", Email);
                            using (SqlDataReader reader = cmd.ExecuteReader())
                            {
                                if (reader.Read())
                                {
                                    string storedPassword = reader.GetString(3);  // password_hash column

                                    // Check if password matches
                                    if (VerifyPassword(Password, storedPassword))
                                    {
                                        int adminId = reader.GetInt32(0);
                                        string adminName = reader.GetString(1);
                                        string adminEmail = reader.GetString(2);

                                        HttpContext.Session.SetInt32("UserId", adminId);
                                        HttpContext.Session.SetString("UserName", adminName);
                                        HttpContext.Session.SetString("UserEmail", adminEmail);
                                        HttpContext.Session.SetString("UserType", "Admin");

                                        SuccessMessage = "Login successful! Welcome Admin " + adminName;
                                        return RedirectToPage("/Dashboard");
                                    }
                                    else
                                    {
                                        // Admin found but wrong password
                                        ErrorMessage = "Invalid password for admin";
                                        return Page();
                                    }
                                }
                            }
                        }

                        ErrorMessage = "User not found";
                        return Page();
                    }

                    ErrorMessage = "Please provide Name (for Driver) or Email (for Passenger/Admin)";
                    return Page();
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = "Database error: " + ex.Message;
                return Page();
            }
        }
        // Add this as a temporary method in Index.cshtml.cs
        // FORCE hash ALL passwords - this will fix plaintext ones
        public void OnGetHashPasswords()
        {
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection conn = new SqlConnection(connectionString))
            {
                conn.Open();

                // ===== FIX PASSENGERS =====
                Console.WriteLine("\n=== HASHING ALL PASSENGERS ===");
                using (var cmd = new SqlCommand("SELECT passenger_id, password_hash FROM Passenger", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    var passengers = new List<(int id, string pass)>();
                    while (reader.Read())
                    {
                        passengers.Add((reader.GetInt32(0), reader.GetString(1)));
                    }

                    foreach (var (id, currentHash) in passengers)
                    {
                        try
                        {
                            // Check if already a valid BCrypt hash
                            bool isAlreadyHashed = currentHash.StartsWith("$2a$") ||
                                                  currentHash.StartsWith("$2b$") ||
                                                  currentHash.StartsWith("$2y$");

                            string finalHash;
                            if (isAlreadyHashed)
                            {
                                finalHash = currentHash;
                                Console.WriteLine($"? Passenger {id}: Already hashed, skipping");
                            }
                            else
                            {
                                // Hash the plaintext password
                                finalHash = BCrypt.Net.BCrypt.HashPassword(currentHash);
                                Console.WriteLine($"? Passenger {id}: Hashed '{currentHash}' -> '{finalHash}'");
                            }

                            using (var updateCmd = new SqlCommand("UPDATE Passenger SET password_hash = @Hash WHERE passenger_id = @Id", conn))
                            {
                                updateCmd.Parameters.AddWithValue("@Hash", finalHash);
                                updateCmd.Parameters.AddWithValue("@Id", id);
                                updateCmd.ExecuteNonQuery();
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"? Passenger {id} ERROR: {ex.Message}");
                        }
                    }
                }

                // ===== FIX DRIVERS =====
                Console.WriteLine("\n=== HASHING ALL DRIVERS ===");
                using (var cmd = new SqlCommand("SELECT driver_id, password_hash FROM Driver", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    var drivers = new List<(int id, string pass)>();
                    while (reader.Read())
                    {
                        drivers.Add((reader.GetInt32(0), reader.GetString(1)));
                    }

                    foreach (var (id, currentHash) in drivers)
                    {
                        try
                        {
                            bool isAlreadyHashed = currentHash.StartsWith("$2a$") ||
                                                  currentHash.StartsWith("$2b$") ||
                                                  currentHash.StartsWith("$2y$");

                            string finalHash;
                            if (isAlreadyHashed)
                            {
                                finalHash = currentHash;
                                Console.WriteLine($"? Driver {id}: Already hashed, skipping");
                            }
                            else
                            {
                                finalHash = BCrypt.Net.BCrypt.HashPassword(currentHash);
                                Console.WriteLine($"? Driver {id}: Hashed '{currentHash}' -> '{finalHash}'");
                            }

                            using (var updateCmd = new SqlCommand("UPDATE Driver SET password_hash = @Hash WHERE driver_id = @Id", conn))
                            {
                                updateCmd.Parameters.AddWithValue("@Hash", finalHash);
                                updateCmd.Parameters.AddWithValue("@Id", id);
                                updateCmd.ExecuteNonQuery();
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"? Driver {id} ERROR: {ex.Message}");
                        }
                    }
                }

                // ===== FIX ADMINS =====
                Console.WriteLine("\n=== HASHING ALL ADMINS ===");
                using (var cmd = new SqlCommand("SELECT admin_id, password_hash FROM Admin", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    var admins = new List<(int id, string pass)>();
                    while (reader.Read())
                    {
                        admins.Add((reader.GetInt32(0), reader.GetString(1)));
                    }

                    foreach (var (id, currentHash) in admins)
                    {
                        try
                        {
                            bool isAlreadyHashed = currentHash.StartsWith("$2a$") ||
                                                  currentHash.StartsWith("$2b$") ||
                                                  currentHash.StartsWith("$2y$");

                            string finalHash;
                            if (isAlreadyHashed)
                            {
                                finalHash = currentHash;
                                Console.WriteLine($"? Admin {id}: Already hashed, skipping");
                            }
                            else
                            {
                                finalHash = BCrypt.Net.BCrypt.HashPassword(currentHash);
                                Console.WriteLine($"? Admin {id}: Hashed '{currentHash}' -> '{finalHash}'");
                            }

                            using (var updateCmd = new SqlCommand("UPDATE Admin SET password_hash = @Hash WHERE admin_id = @Id", conn))
                            {
                                updateCmd.Parameters.AddWithValue("@Hash", finalHash);
                                updateCmd.Parameters.AddWithValue("@Id", id);
                                updateCmd.ExecuteNonQuery();
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"? Admin {id} ERROR: {ex.Message}");
                        }
                    }
                }

                Console.WriteLine("\n??? ALL PASSWORDS PROCESSED SUCCESSFULLY ???");
            }
        }// TEMPORARY FIX: Support both plaintext and hashed passwords
         // Add this helper method to your IndexModel class
        private bool VerifyPassword(string enteredPassword, string storedPassword)
        {
            try
            {
                // First, try BCrypt (for already-hashed passwords)
                if (storedPassword.StartsWith("$2a$") || storedPassword.StartsWith("$2b$") || storedPassword.StartsWith("$2y$"))
                {
                    return BCrypt.Net.BCrypt.Verify(enteredPassword, storedPassword);
                }

                // If not BCrypt, try direct plaintext comparison
                if (enteredPassword == storedPassword)
                {
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Password verification error: {ex.Message}");
                return false;
            }
        }

      
        public IActionResult OnPostRegister()
        {
            // Validate all fields are filled
            if (string.IsNullOrEmpty(Name) || string.IsNullOrEmpty(Email) ||
                string.IsNullOrEmpty(Phone) || string.IsNullOrEmpty(UserType) ||
                string.IsNullOrEmpty(Password) || string.IsNullOrEmpty(ConfirmPassword))
            {
                ErrorMessage = "Please fill all fields";
                return Page();
            }

            // Validate password matches confirmation
            if (Password != ConfirmPassword)
            {
                ErrorMessage = "Passwords do not match";
                return Page();
            }

            // Validate password length (minimum 6 characters)
            if (Password.Length < 6)
            {
                ErrorMessage = "Password must be at least 6 characters long";
                return Page();
            }

            // Prevent Admin registration from form (security)
            if (UserType == "Admin")
            {
                ErrorMessage = "Admin accounts cannot be created through registration. Please contact an administrator.";
                return Page();
            }

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Check if email already exists
                    string checkEmailQuery = "SELECT COUNT(*) FROM Passenger WHERE email = @Email";
                    using (SqlCommand cmd = new SqlCommand(checkEmailQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@Email", Email);
                        int count = (int)cmd.ExecuteScalar();
                        if (count > 0)
                        {
                            ErrorMessage = "Email already exists";
                            return Page();
                        }
                    }

                    // Check if phone already exists
                    string checkPhoneQuery = "SELECT COUNT(*) FROM Passenger WHERE phone = @Phone UNION ALL SELECT COUNT(*) FROM Driver WHERE phone = @Phone";
                    using (SqlCommand cmd = new SqlCommand(checkPhoneQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@Phone", Phone);
                        int count = (int)cmd.ExecuteScalar();
                        if (count > 0)
                        {
                            ErrorMessage = "Phone number already registered";
                            return Page();
                        }
                    }

                    if (UserType == "Passenger")
                    {
                        // Create Wallet first
                        string walletQuery = "INSERT INTO Wallet (balance, type) VALUES (0.00, @Type); SELECT SCOPE_IDENTITY();";
                        int walletId;
                        using (SqlCommand cmd = new SqlCommand(walletQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Type", UserType);
                            walletId = Convert.ToInt32(cmd.ExecuteScalar());
                        }

                        // Insert Passenger with password
                        string insertPassengerQuery = "INSERT INTO Passenger (name, phone, email, wallet_id, password_hash) VALUES (@Name, @Phone, @Email, @WalletId, @Password)";
                        using (SqlCommand cmd = new SqlCommand(insertPassengerQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Name", Name);
                            cmd.Parameters.AddWithValue("@Phone", Phone);
                            cmd.Parameters.AddWithValue("@Email", Email);
                            cmd.Parameters.AddWithValue("@WalletId", walletId);
                            string hashedPassword = BCrypt.Net.BCrypt.HashPassword(Password);
                            cmd.Parameters.AddWithValue("@Password", hashedPassword); // Store password
                            cmd.ExecuteNonQuery();
                        }

                        // Record transaction
                        string transactionQuery = "INSERT INTO Transaction_Table (wallet_id, amount, type, date) VALUES (@WalletId, 0.00, 'Account Created', @Date)";
                        using (SqlCommand cmd = new SqlCommand(transactionQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@WalletId", walletId);
                            cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                            cmd.ExecuteNonQuery();
                        }
                    }
                    else if (UserType == "Driver")
                    {
                        // Create Wallet first
                        string walletQuery = "INSERT INTO Wallet (balance, type) VALUES (0.00, @Type); SELECT SCOPE_IDENTITY();";
                        int walletId;
                        using (SqlCommand cmd = new SqlCommand(walletQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Type", UserType);
                            walletId = Convert.ToInt32(cmd.ExecuteScalar());
                        }

                        // Insert Driver with password
                        string insertDriverQuery = "INSERT INTO Driver (name, phone, license_number, rating, password_hash, wallet_id) VALUES (@Name, @Phone, @License, 5.0, @Password, @WalletId)";
                        using (SqlCommand cmd = new SqlCommand(insertDriverQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@Name", Name);
                            cmd.Parameters.AddWithValue("@Phone", Phone);
                            cmd.Parameters.AddWithValue("@License", "TEMP" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper());
                            string hashedPassword = BCrypt.Net.BCrypt.HashPassword(Password);
                            cmd.Parameters.AddWithValue("@Password", hashedPassword); // Store password
                            cmd.Parameters.AddWithValue("@WalletId", walletId);
                            cmd.ExecuteNonQuery();
                        }

                        // Record transaction
                        string transactionQuery = "INSERT INTO Transaction_Table (wallet_id, amount, type, date) VALUES (@WalletId, 0.00, 'Account Created', @Date)";
                        using (SqlCommand cmd = new SqlCommand(transactionQuery, conn))
                        {
                            cmd.Parameters.AddWithValue("@WalletId", walletId);
                            cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                            cmd.ExecuteNonQuery();
                        }
                    }

                    SuccessMessage = "Registration successful! Please login with your credentials.";
                    return Page();
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = "Registration error: " + ex.Message;
                return Page();
            }
        }
    }
}
        