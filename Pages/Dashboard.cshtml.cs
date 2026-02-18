using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using System.ComponentModel.DataAnnotations;

namespace DatabaseProj.mowasLa.Pages
{
    public class DashboardModel : PageModel
    {
        private readonly IConfiguration _configuration;
        private const decimal BASE_FARE = 30.00M; // Base fare
        private const decimal RATE_PER_KM = 5.00M; // Rate per kilometer
        private const int SESSION_TIMEOUT_MINUTES = 30;

        // Display Properties
        public string UserName { get; set; }
        public string UserType { get; set; }
        public decimal WalletBalance { get; set; }
        public decimal TotalEarnings { get; set; } 
        public int TotalRides { get; set; }
        public int CompletedRides { get; set; }

        public List<RideDetails> RecentRides { get; set; } = new List<RideDetails>();
        public List<DriverInfo> AvailableDrivers { get; set; } = new List<DriverInfo>();
        public List<TransactionInfo> Transactions { get; set; } = new List<TransactionInfo>();
        public List<UserInfo> AllUsers { get; set; } = new List<UserInfo>();
        public List<LocationInfo> Locations { get; set; } = new List<LocationInfo>();
        public double DriverRating { get; set; }
        public List<FeedbackInfo> DriverFeedbacks { get; set; } = new List<FeedbackInfo>();

        // Form Properties
        [BindProperty]
        [Range(0.01, 100000, ErrorMessage = "Amount must be between 0.01 and 100000")]
        public decimal TopUpAmount { get; set; }

        [BindProperty]
        [Range(1, int.MaxValue, ErrorMessage = "Please select a valid driver")]
        public int SelectedDriverId { get; set; }

        [BindProperty]
        [Range(1, int.MaxValue, ErrorMessage = "Please select start location")]
        public int StartLocationId { get; set; }

        [BindProperty]
        [Range(1, int.MaxValue, ErrorMessage = "Please select end location")]
        public int EndLocationId { get; set; }

        [BindProperty]
        public int RideIdToCancel { get; set; }

        [BindProperty]
        public int RideIdForFeedback { get; set; }

        [BindProperty]
        [Range(1, 5, ErrorMessage = "Rating must be between 1 and 5")]
        public int FeedbackRating { get; set; }

        [BindProperty]
        [StringLength(500, ErrorMessage = "Comment cannot exceed 500 characters")]
        public string FeedbackComment { get; set; }

        [BindProperty]
        public int RideIdToComplete { get; set; }

        public DashboardModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public IActionResult OnGet()
        {
            if (!ValidateSession())
            {
                return RedirectToPage("/Index");
            }

            UserName = HttpContext.Session.GetString("UserName") ?? "User";
            UserType = HttpContext.Session.GetString("UserType") ?? "Passenger";

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Load locations for all users
                    LoadLocations(conn);

                    if (UserType == "Passenger")
                    {
                        LoadPassengerData(conn);
                    }
                    else if (UserType == "Driver")
                    {
                        LoadDriverData(conn);
                    }
                    else if (UserType == "Admin")
                    {
                        LoadAdminData(conn);
                    }
                }
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Error loading dashboard. Please refresh the page.";
                Console.Error.WriteLine($"Dashboard Load Error: {ex.Message}");
            }

            return Page();
        }

        // ==================== VALIDATION METHODS ====================

        private bool ValidateSession()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var userType = HttpContext.Session.GetString("UserType");
            var sessionTime = HttpContext.Session.GetString("SessionStartTime");

            if (userId == null || string.IsNullOrEmpty(userType))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(sessionTime) && DateTime.TryParse(sessionTime, out var startTime))
            {
                if ((DateTime.Now - startTime).TotalMinutes > SESSION_TIMEOUT_MINUTES)
                {
                    HttpContext.Session.Clear();
                    TempData["ErrorMessage"] = "Session expired. Please login again.";
                    return false;
                }
            }

            return true;
        }

        private bool ValidateWalletBalance(SqlConnection conn, int walletId, decimal requiredAmount)
        {
            try
            {
                string query = "SELECT balance FROM Wallet WHERE wallet_id = @WalletId";
                using (SqlCommand cmd = new SqlCommand(query, conn))
                {
                    cmd.Parameters.AddWithValue("@WalletId", walletId);
                    var result = cmd.ExecuteScalar();

                    if (result == null || result == DBNull.Value)
                    {
                        return false;
                    }

                    decimal balance = Convert.ToDecimal(result);
                    return balance >= requiredAmount;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Wallet Validation Error: {ex.Message}");
                return false;
            }
        }

        // ==================== FARE CALCULATION ====================

        private decimal CalculateFare(SqlConnection conn, int startLocationId, int endLocationId)
        {
            try
            {
                // Get coordinates for both locations
                string locationQuery = "SELECT latitude, longitude FROM Location WHERE location_id = @LocationId";

                decimal startLat = 0, startLon = 0, endLat = 0, endLon = 0;

                using (SqlCommand cmd = new SqlCommand(locationQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@LocationId", startLocationId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            startLat = reader.GetDecimal(0);
                            startLon = reader.GetDecimal(1);
                        }
                    }
                }

                using (SqlCommand cmd = new SqlCommand(locationQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@LocationId", endLocationId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            endLat = reader.GetDecimal(0);
                            endLon = reader.GetDecimal(1);
                        }
                    }
                }

                // Calculate distance using Haversine formula
                double distance = CalculateDistance((double)startLat, (double)startLon, (double)endLat, (double)endLon);

                // Calculate fare: base fare + (distance * rate per km)
                decimal fare = BASE_FARE + (decimal)distance * RATE_PER_KM;

                return Math.Round(fare, 2);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Fare Calculation Error: {ex.Message}");
                return BASE_FARE; // Return base fare if calculation fails
            }
        }

        private double CalculateDistance(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371; // Earth radius in kilometers

            double dLat = ToRadians(lat2 - lat1);
            double dLon = ToRadians(lon2 - lon1);

            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                      Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                      Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            double distance = R * c;

            return distance;
        }

        private double ToRadians(double degrees)
        {
            return degrees * Math.PI / 180;
        }

        // ==================== DATA LOADING METHODS ====================

        private void LoadLocations(SqlConnection conn)
        {
            try
            {
                string query = "SELECT location_id, street, latitude, longitude FROM Location ORDER BY street";
                using (SqlCommand cmd = new SqlCommand(query, conn))
                {
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            Locations.Add(new LocationInfo
                            {
                                LocationId = reader.GetInt32(0),
                                Street = reader.GetString(1),
                                Latitude = reader.GetDecimal(2),
                                Longitude = reader.GetDecimal(3)
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Load Locations Error: {ex.Message}");
            }
        }

        private void LoadPassengerData(SqlConnection conn)
        {
            int passengerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int walletId = HttpContext.Session.GetInt32("WalletId") ?? 0;

            try
            {
                // Get wallet balance
                string walletQuery = "SELECT balance FROM Wallet WHERE wallet_id = @WalletId";
                using (SqlCommand cmd = new SqlCommand(walletQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@WalletId", walletId);
                    var result = cmd.ExecuteScalar();
                    WalletBalance = result != null ? Convert.ToDecimal(result) : 0;
                }

                // Get rides statistics
                string totalRidesQuery = "SELECT COUNT(*) FROM Ride WHERE passenger_id = @PassengerId";
                using (SqlCommand cmd = new SqlCommand(totalRidesQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@PassengerId", passengerId);
                    TotalRides = (int)cmd.ExecuteScalar();
                }

                string completedQuery = "SELECT COUNT(*) FROM Ride WHERE passenger_id = @PassengerId AND status = 'completed'";
                using (SqlCommand cmd = new SqlCommand(completedQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@PassengerId", passengerId);
                    CompletedRides = (int)cmd.ExecuteScalar();
                }

                // Get recent rides with location info
                string ridesQuery = @"SELECT TOP 10 r.ride_id, r.date, r.status, r.fare,
                                     l1.street as start_location, l2.street as end_location
                                     FROM Ride r
                                     INNER JOIN Route rt ON r.route_id = rt.route_id
                                     INNER JOIN Location l1 ON rt.start_location = l1.location_id
                                     INNER JOIN Location l2 ON rt.end_location = l2.location_id
                                     WHERE r.passenger_id = @PassengerId 
                                     ORDER BY r.date DESC";
                using (SqlCommand cmd = new SqlCommand(ridesQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@PassengerId", passengerId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            RecentRides.Add(new RideDetails
                            {
                                RideId = reader.GetInt32(0),
                                Date = reader.GetDateTime(1),
                                Status = reader.GetString(2),
                                Fare = reader.GetDecimal(3),
                                StartLocation = reader.GetString(4),
                                EndLocation = reader.GetString(5)
                            });
                        }
                    }
                }

                // Get available drivers
                string driversQuery = @"SELECT d.driver_id, d.name, d.rating, v.model, v.plate_number 
                                       FROM Driver d 
                                       INNER JOIN Vehicle v ON d.driver_id = v.driver_id";
                using (SqlCommand cmd = new SqlCommand(driversQuery, conn))
                {
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            AvailableDrivers.Add(new DriverInfo
                            {
                                DriverId = reader.GetInt32(0),
                                Name = reader.GetString(1),
                                Rating = reader.GetDouble(2),
                                VehicleModel = reader.GetString(3),
                                PlateNumber = reader.GetString(4)
                            });
                        }
                    }
                }

                // Get transaction history
                string transQuery = @"SELECT transaction_id, amount, type, date FROM Transaction_Table 
                                     WHERE wallet_id = @WalletId ORDER BY date DESC";
                using (SqlCommand cmd = new SqlCommand(transQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@WalletId", walletId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            Transactions.Add(new TransactionInfo
                            {
                                TransactionId = reader.GetInt32(0),
                                Amount = reader.GetDecimal(1),
                                Type = reader.GetString(2),
                                Date = reader.GetDateTime(3)
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Load Passenger Data Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error loading passenger data.";
            }
        }

        private void LoadDriverData(SqlConnection conn)
        {
            int driverId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int walletId = 0;

            try
            {
                // Get driver info and wallet_id
                string driverQuery = "SELECT rating, wallet_id FROM Driver WHERE driver_id = @DriverId";
                using (SqlCommand cmd = new SqlCommand(driverQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@DriverId", driverId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            DriverRating = reader.GetDouble(0);
                            walletId = reader.GetInt32(1);
                        }
                    }
                }

                // Get current wallet balance (what driver has now)
                string walletQuery = "SELECT balance FROM Wallet WHERE wallet_id = @WalletId";
                using (SqlCommand cmd = new SqlCommand(walletQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@WalletId", walletId);
                    var result = cmd.ExecuteScalar();
                    WalletBalance = result != null ? Convert.ToDecimal(result) : 0;
                }

                // Get total earnings (sum of all completed rides)
                string earningsQuery = "SELECT COALESCE(SUM(fare), 0) FROM Ride WHERE driver_id = @DriverId AND status = 'completed'";
                using (SqlCommand cmd = new SqlCommand(earningsQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@DriverId", driverId);
                    var result = cmd.ExecuteScalar();
                    TotalEarnings = result != null ? Convert.ToDecimal(result) : 0;
                }

                // Get rides statistics
                string totalRidesQuery = "SELECT COUNT(*) FROM Ride WHERE driver_id = @DriverId";
                using (SqlCommand cmd = new SqlCommand(totalRidesQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@DriverId", driverId);
                    TotalRides = (int)cmd.ExecuteScalar();
                }

                string completedQuery = "SELECT COUNT(*) FROM Ride WHERE driver_id = @DriverId AND status = 'completed'";
                using (SqlCommand cmd = new SqlCommand(completedQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@DriverId", driverId);
                    CompletedRides = (int)cmd.ExecuteScalar();
                }

                // Get recent rides with location info
                string ridesQuery = @"SELECT TOP 10 r.ride_id, r.date, r.status, r.fare,
                             l1.street as start_location, l2.street as end_location
                             FROM Ride r
                             INNER JOIN Route rt ON r.route_id = rt.route_id
                             INNER JOIN Location l1 ON rt.start_location = l1.location_id
                             INNER JOIN Location l2 ON rt.end_location = l2.location_id
                             WHERE r.driver_id = @DriverId 
                             ORDER BY r.date DESC";
                using (SqlCommand cmd = new SqlCommand(ridesQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@DriverId", driverId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            RecentRides.Add(new RideDetails
                            {
                                RideId = reader.GetInt32(0),
                                Date = reader.GetDateTime(1),
                                Status = reader.GetString(2),
                                Fare = reader.GetDecimal(3),
                                StartLocation = reader.GetString(4),
                                EndLocation = reader.GetString(5)
                            });
                        }
                    }
                }

                // Get driver feedback
                string feedbackQuery = @"SELECT f.rating, f.comment, r.date, p.name 
                                FROM Feedback f 
                                INNER JOIN Ride r ON f.ride_id = r.ride_id 
                                INNER JOIN Passenger p ON r.passenger_id = p.passenger_id 
                                WHERE r.driver_id = @DriverId 
                                ORDER BY r.date DESC";
                using (SqlCommand cmd = new SqlCommand(feedbackQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@DriverId", driverId);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            DriverFeedbacks.Add(new FeedbackInfo
                            {
                                Rating = reader.GetInt32(0),
                                Comment = reader.GetString(1) ?? "",
                                Date = reader.GetDateTime(2),
                                PassengerName = reader.GetString(3)
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Load Driver Data Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error loading driver data.";
            }
        }
        private void LoadAdminData(SqlConnection conn)
        {
            try
            {
                // Get system statistics
                string totalRidesQuery = "SELECT COUNT(*) FROM Ride";
                using (SqlCommand cmd = new SqlCommand(totalRidesQuery, conn))
                {
                    TotalRides = (int)cmd.ExecuteScalar();
                }

                string completedQuery = "SELECT COUNT(*) FROM Ride WHERE status = 'completed'";
                using (SqlCommand cmd = new SqlCommand(completedQuery, conn))
                {
                    CompletedRides = (int)cmd.ExecuteScalar();
                }

                // Get all recent rides
                string ridesQuery = @"SELECT TOP 10 ride_id, date, status, fare FROM Ride ORDER BY date DESC";
                using (SqlCommand cmd = new SqlCommand(ridesQuery, conn))
                {
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            RecentRides.Add(new RideDetails
                            {
                                RideId = reader.GetInt32(0),
                                Date = reader.GetDateTime(1),
                                Status = reader.GetString(2),
                                Fare = reader.GetDecimal(3)
                            });
                        }
                    }
                }

                // Get all users
                string passengersQuery = @"SELECT 'Passenger' AS UserType, passenger_id AS UserId, name, email, phone FROM Passenger";
                using (SqlCommand cmd = new SqlCommand(passengersQuery, conn))
                {
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            AllUsers.Add(new UserInfo
                            {
                                UserType = reader.GetString(0),
                                UserId = reader.GetInt32(1),
                                Name = reader.GetString(2),
                                Email = reader.GetString(3),
                                Phone = reader.GetString(4)
                            });
                        }
                    }
                }

                string driversQuery = @"SELECT 'Driver' AS UserType, driver_id AS UserId, name, phone FROM Driver";
                using (SqlCommand cmd = new SqlCommand(driversQuery, conn))
                {
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            AllUsers.Add(new UserInfo
                            {
                                UserType = reader.GetString(0),
                                UserId = reader.GetInt32(1),
                                Name = reader.GetString(2),
                                Phone = reader.GetString(3)
                            });
                        }
                    }
                }

                // Get transactions
                string transQuery = @"SELECT TOP 20 t.transaction_id, t.amount, t.type, t.date 
                                     FROM Transaction_Table t 
                                     INNER JOIN Wallet w ON t.wallet_id = w.wallet_id 
                                     ORDER BY t.date DESC";
                using (SqlCommand cmd = new SqlCommand(transQuery, conn))
                {
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            Transactions.Add(new TransactionInfo
                            {
                                TransactionId = reader.GetInt32(0),
                                Amount = reader.GetDecimal(1),
                                Type = reader.GetString(2),
                                Date = reader.GetDateTime(3)
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Load Admin Data Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error loading admin data.";
            }
        }

        // ==================== PASSENGER OPERATIONS ====================

        public IActionResult OnPostTopUp()
        {
            if (!ValidateSession())
                return RedirectToPage("/Index");

            if (TopUpAmount <= 0)
            {
                TempData["ErrorMessage"] = "Please enter a valid amount";
                return RedirectToPage();
            }

            int walletId = HttpContext.Session.GetInt32("WalletId") ?? 0;
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Update wallet balance
                    string updateQuery = "UPDATE Wallet SET balance = balance + @Amount WHERE wallet_id = @WalletId";
                    using (SqlCommand cmd = new SqlCommand(updateQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@Amount", TopUpAmount);
                        cmd.Parameters.AddWithValue("@WalletId", walletId);
                        cmd.ExecuteNonQuery();
                    }

                    // Record transaction
                    string transactionQuery = "INSERT INTO Transaction_Table (wallet_id, amount, type, date) VALUES (@WalletId, @Amount, 'Wallet Top-up', @Date)";
                    using (SqlCommand cmd = new SqlCommand(transactionQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@WalletId", walletId);
                        cmd.Parameters.AddWithValue("@Amount", TopUpAmount);
                        cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                        cmd.ExecuteNonQuery();
                    }

                    TempData["SuccessMessage"] = $"Successfully added EGP {TopUpAmount:F2} to your wallet!";
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Top-up Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error processing top-up. Please try again.";
            }

            return RedirectToPage();
        }

        public IActionResult OnPostBookRide()
        {
            if (!ValidateSession())
                return RedirectToPage("/Index");

            Console.WriteLine($"=== BOOKING STARTED ===");
            Console.WriteLine($"SelectedDriverId: {SelectedDriverId}");
            Console.WriteLine($"StartLocationId: {StartLocationId}");
            Console.WriteLine($"EndLocationId: {EndLocationId}");

            if (SelectedDriverId <= 0 || StartLocationId <= 0 || EndLocationId <= 0)
            {
                TempData["ErrorMessage"] = "Please select driver and locations";
                return RedirectToPage();
            }

            if (StartLocationId == EndLocationId)
            {
                TempData["ErrorMessage"] = "Start and end locations must be different";
                return RedirectToPage();
            }

            int passengerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int walletId = HttpContext.Session.GetInt32("WalletId") ?? 0;
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            Console.WriteLine($"PassengerId: {passengerId}, WalletId: {walletId}");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Calculate fare BEFORE transaction
                    decimal calculatedFare = CalculateFare(conn, StartLocationId, EndLocationId);
                    Console.WriteLine($"Calculated Fare: EGP {calculatedFare}");

                    // Validate balance BEFORE transaction
                    if (!ValidateWalletBalance(conn, walletId, calculatedFare))
                    {
                        TempData["ErrorMessage"] = $"Insufficient balance. Need EGP {calculatedFare:F2}. Please top up your wallet.";
                        return RedirectToPage();
                    }

                    Console.WriteLine("Balance validated successfully");

                    // START TRANSACTION - all database changes must succeed or fail together
                    using (SqlTransaction transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // 1. Get or create route INSIDE transaction
                            int routeId = GetOrCreateRouteInTransaction(conn, transaction, StartLocationId, EndLocationId);
                            Console.WriteLine($"Route ID: {routeId}");

                            // 2. Create the ride
                            string insertRideQuery = @"
                        INSERT INTO Ride (passenger_id, driver_id, route_id, status, date, fare) 
                        VALUES (@PassengerId, @DriverId, @RouteId, 'ongoing', @Date, @Fare);
                        SELECT CAST(SCOPE_IDENTITY() as int);";

                            int rideId;
                            using (SqlCommand cmd = new SqlCommand(insertRideQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@PassengerId", passengerId);
                                cmd.Parameters.AddWithValue("@DriverId", SelectedDriverId);
                                cmd.Parameters.AddWithValue("@RouteId", routeId);
                                cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                                cmd.Parameters.AddWithValue("@Fare", calculatedFare);
                                rideId = (int)cmd.ExecuteScalar();
                            }
                            Console.WriteLine($"? Ride created: #{rideId}");

                            // 3. Deduct from wallet
                            string deductQuery = "UPDATE Wallet SET balance = balance - @Amount WHERE wallet_id = @WalletId";
                            using (SqlCommand cmd = new SqlCommand(deductQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@Amount", calculatedFare);
                                cmd.Parameters.AddWithValue("@WalletId", walletId);
                                int rowsAffected = cmd.ExecuteNonQuery();
                                Console.WriteLine($"? Wallet updated: {rowsAffected} row(s)");

                                if (rowsAffected == 0)
                                {
                                    throw new Exception("Failed to deduct from wallet - wallet_id not found");
                                }
                            }

                            // 4. Record transaction (negative amount for deduction)
                            string transactionQuery = @"
                        INSERT INTO Transaction_Table (wallet_id, amount, type, date) 
                        VALUES (@WalletId, @Amount, 'Ride Payment', @Date)";
                            using (SqlCommand cmd = new SqlCommand(transactionQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@WalletId", walletId);
                                cmd.Parameters.AddWithValue("@Amount", -calculatedFare); // Negative for deduction
                                cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                                cmd.ExecuteNonQuery();
                            }
                            Console.WriteLine($"? Transaction recorded: -EGP {calculatedFare}");

                            // 5. Create payment record
                            string paymentQuery = @"
                        INSERT INTO Payment (ride_id, amount, method, date) 
                        VALUES (@RideId, @Amount, 'Wallet', @Date)";
                            using (SqlCommand cmd = new SqlCommand(paymentQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@RideId", rideId);
                                cmd.Parameters.AddWithValue("@Amount", calculatedFare);
                                cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                                cmd.ExecuteNonQuery();
                            }
                            Console.WriteLine($"? Payment recorded: EGP {calculatedFare}");

                            // COMMIT - Make all changes permanent
                            transaction.Commit();
                            Console.WriteLine("=== ??? TRANSACTION COMMITTED SUCCESSFULLY ??? ===");

                            TempData["SuccessMessage"] = $"?? Ride booked! Ride #{rideId} | Fare: EGP {calculatedFare:F2} deducted from wallet";
                        }
                        catch (Exception ex)
                        {
                            // ROLLBACK - Undo all changes if anything fails
                            transaction.Rollback();
                            Console.Error.WriteLine($"? TRANSACTION ROLLED BACK");
                            Console.Error.WriteLine($"Error: {ex.Message}");
                            Console.Error.WriteLine($"Stack: {ex.StackTrace}");
                            throw; // Re-throw to outer catch
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"=== ? BOOKING FAILED ===");
                Console.Error.WriteLine($"Error: {ex.Message}");
                TempData["ErrorMessage"] = $"Booking failed: {ex.Message}";
            }

            return RedirectToPage();
        }

        // NEW METHOD: GetOrCreateRoute that works INSIDE a transaction
        private int GetOrCreateRouteInTransaction(SqlConnection conn, SqlTransaction transaction, int startLocationId, int endLocationId)
        {
            // Check if route already exists
            string checkQuery = "SELECT route_id FROM Route WHERE start_location = @Start AND end_location = @End";
            using (SqlCommand cmd = new SqlCommand(checkQuery, conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Start", startLocationId);
                cmd.Parameters.AddWithValue("@End", endLocationId);
                var result = cmd.ExecuteScalar();

                if (result != null)
                {
                    int existingRouteId = Convert.ToInt32(result);
                    Console.WriteLine($"Using existing route: {existingRouteId}");
                    return existingRouteId;
                }
            }

            // Create new route if it doesn't exist
            string insertQuery = @"
        INSERT INTO Route (start_location, end_location) 
        VALUES (@Start, @End); 
        SELECT CAST(SCOPE_IDENTITY() as int);";

            using (SqlCommand cmd = new SqlCommand(insertQuery, conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Start", startLocationId);
                cmd.Parameters.AddWithValue("@End", endLocationId);
                int newRouteId = Convert.ToInt32(cmd.ExecuteScalar());
                Console.WriteLine($"Created new route: {newRouteId}");
                return newRouteId;
            }
        }

        // You can DELETE the old GetOrCreateRoute method since we're not using it anymore

        public IActionResult OnPostCancelRide()
        {
            if (!ValidateSession())
                return RedirectToPage("/Index");

            if (RideIdToCancel <= 0)
            {
                TempData["ErrorMessage"] = "Invalid ride ID";
                return RedirectToPage();
            }

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Get ride details
                    string getRideQuery = "SELECT passenger_id, fare, status FROM Ride WHERE ride_id = @RideId";
                    int passengerId = 0;
                    decimal rideFare = 0;
                    string status = "";
                    int walletId = 0;

                    using (SqlCommand cmd = new SqlCommand(getRideQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@RideId", RideIdToCancel);
                        using (SqlDataReader reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                passengerId = reader.GetInt32(0);
                                rideFare = reader.GetDecimal(1);
                                status = reader.GetString(2);
                            }
                        }
                    }

                    if (status != "ongoing")
                    {
                        TempData["ErrorMessage"] = "Only ongoing rides can be cancelled.";
                        return RedirectToPage();
                    }

                    // Get wallet ID
                    string walletQuery = "SELECT wallet_id FROM Passenger WHERE passenger_id = @PassengerId";
                    using (SqlCommand cmd = new SqlCommand(walletQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@PassengerId", passengerId);
                        var result = cmd.ExecuteScalar();
                        if (result != null)
                            walletId = Convert.ToInt32(result);
                    }

                    // Cancel ride
                    string updateQuery = "UPDATE Ride SET status = 'cancelled' WHERE ride_id = @RideId";
                    using (SqlCommand cmd = new SqlCommand(updateQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@RideId", RideIdToCancel);
                        cmd.ExecuteNonQuery();
                    }

                    // Refund wallet
                    string refundQuery = "UPDATE Wallet SET balance = balance + @Amount WHERE wallet_id = @WalletId";
                    using (SqlCommand cmd = new SqlCommand(refundQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@Amount", rideFare);
                        cmd.Parameters.AddWithValue("@WalletId", walletId);
                        cmd.ExecuteNonQuery();
                    }

                    // Record refund
                    string transQuery = "INSERT INTO Transaction_Table (wallet_id, amount, type, date) VALUES (@WalletId, @Amount, 'Ride Cancellation Refund', @Date)";
                    using (SqlCommand cmd = new SqlCommand(transQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@WalletId", walletId);
                        cmd.Parameters.AddWithValue("@Amount", rideFare);
                        cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                        cmd.ExecuteNonQuery();
                    }

                    TempData["SuccessMessage"] = $"Ride cancelled! EGP {rideFare:F2} refunded.";
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cancel Ride Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error cancelling ride.";
            }

            return RedirectToPage();
        }

        public IActionResult OnPostSubmitFeedback()
        {
            if (!ValidateSession())
                return RedirectToPage("/Index");

            if (!ModelState.IsValid || FeedbackRating < 1 || FeedbackRating > 5)
            {
                TempData["ErrorMessage"] = "Please provide valid feedback (rating: 1-5)";
                return RedirectToPage();
            }

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    string insertQuery = "INSERT INTO Feedback (ride_id, rating, comment) VALUES (@RideId, @Rating, @Comment)";
                    using (SqlCommand cmd = new SqlCommand(insertQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@RideId", RideIdForFeedback);
                        cmd.Parameters.AddWithValue("@Rating", FeedbackRating);
                        cmd.Parameters.AddWithValue("@Comment", FeedbackComment ?? "");
                        cmd.ExecuteNonQuery();
                    }

                    TempData["SuccessMessage"] = "Feedback submitted successfully!";
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Feedback Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error submitting feedback.";
            }

            return RedirectToPage();
        }

        public IActionResult OnPostCompleteRide()
        {
            if (!ValidateSession())
                return RedirectToPage("/Index");

            int driverId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // Get ride fare and wallet info before updating
                    string getRideQuery = "SELECT fare FROM Ride WHERE ride_id = @RideId AND driver_id = @DriverId AND status = 'ongoing'";
                    decimal rideFare = 0;

                    using (SqlCommand cmd = new SqlCommand(getRideQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@RideId", RideIdToComplete);
                        cmd.Parameters.AddWithValue("@DriverId", driverId);
                        var result = cmd.ExecuteScalar();
                        if (result != null)
                            rideFare = Convert.ToDecimal(result);
                        else
                        {
                            TempData["ErrorMessage"] = "Ride not found or already completed.";
                            return RedirectToPage();
                        }
                    }

                    // Get driver's wallet_id
                    string getWalletQuery = "SELECT wallet_id FROM Driver WHERE driver_id = @DriverId";
                    int walletId = 0;

                    using (SqlCommand cmd = new SqlCommand(getWalletQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@DriverId", driverId);
                        var result = cmd.ExecuteScalar();
                        if (result != null)
                            walletId = Convert.ToInt32(result);
                    }

                    // ===== START TRANSACTION =====
                    using (SqlTransaction transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            // 1. Update ride status to completed
                            string updateRideQuery = "UPDATE Ride SET status = 'completed' WHERE ride_id = @RideId AND driver_id = @DriverId AND status = 'ongoing'";
                            using (SqlCommand cmd = new SqlCommand(updateRideQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@RideId", RideIdToComplete);
                                cmd.Parameters.AddWithValue("@DriverId", driverId);
                                int rows = cmd.ExecuteNonQuery();

                                if (rows == 0)
                                {
                                    throw new Exception("Could not update ride");
                                }
                            }

                            // 2. Add earnings to driver's wallet
                            string addToWalletQuery = "UPDATE Wallet SET balance = balance + @Amount WHERE wallet_id = @WalletId";
                            using (SqlCommand cmd = new SqlCommand(addToWalletQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@Amount", rideFare);
                                cmd.Parameters.AddWithValue("@WalletId", walletId);
                                cmd.ExecuteNonQuery();
                            }

                            // 3. Record transaction in driver's wallet
                            string transactionQuery = @"
                        INSERT INTO Transaction_Table (wallet_id, amount, type, date) 
                        VALUES (@WalletId, @Amount, 'Ride Earnings', @Date)";
                            using (SqlCommand cmd = new SqlCommand(transactionQuery, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue("@WalletId", walletId);
                                cmd.Parameters.AddWithValue("@Amount", rideFare);
                                cmd.Parameters.AddWithValue("@Date", DateTime.Now);
                                cmd.ExecuteNonQuery();
                            }

                            // COMMIT transaction
                            transaction.Commit();
                            TempData["SuccessMessage"] = $"Ride completed! Earned EGP {rideFare:F2}";
                        }
                        catch (Exception ex)
                        {
                            transaction.Rollback();
                            TempData["ErrorMessage"] = $"Error: {ex.Message}";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Complete Ride Error: {ex.Message}");
                TempData["ErrorMessage"] = "Error completing ride.";
            }

            return RedirectToPage();
        }
        public IActionResult OnPostLogout()
        {
            HttpContext.Session.Clear();
            TempData["SuccessMessage"] = "Logged out successfully.";
            return RedirectToPage("/Index");
        }
    }

    // ==================== DATA MODELS ====================

    public class RideDetails
    {
        public int RideId { get; set; }
        public DateTime Date { get; set; }
        public string Status { get; set; }
        public decimal Fare { get; set; }
        public string StartLocation { get; set; }
        public string EndLocation { get; set; }
    }

    public class DriverInfo
    {
        public int DriverId { get; set; }
        public string Name { get; set; }
        public double Rating { get; set; }
        public string VehicleModel { get; set; }
        public string PlateNumber { get; set; }
        public decimal TotalEarnings { get; set; }  
    }

    public class LocationInfo
    {
        public int LocationId { get; set; }
        public string Street { get; set; }
        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }
    }

    public class TransactionInfo
    {
        public int TransactionId { get; set; }
        public decimal Amount { get; set; }
        public string Type { get; set; }
        public DateTime Date { get; set; }
    }

    public class UserInfo
    {
        public string UserType { get; set; }
        public int UserId { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
    }

    public class FeedbackInfo
    {
        public int Rating { get; set; }
        public string Comment { get; set; }
        public DateTime Date { get; set; }
        public string PassengerName { get; set; }
    }
}