using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace DatabaseProj.mowasLa.Pages
{
    public class ReportsModel : PageModel
    {
        private readonly IConfiguration _configuration;

        public string AdminName { get; set; }

        // System Overview
        public int TotalRides { get; set; }
        public int CompletedRides { get; set; }
        public decimal CompletionRate { get; set; }

        // Revenue
        public decimal TotalRevenue { get; set; }
        public decimal AverageFare { get; set; }
        public decimal MaxFare { get; set; }

        // Users
        public int TotalPassengers { get; set; }
        public int TotalDrivers { get; set; }
        public int TotalAdmins { get; set; }

        // Collections
        public List<DriverReport> TopDrivers { get; set; } = new();
        public List<RouteReport> PopularRoutes { get; set; } = new();
        public List<PaymentMethodReport> PaymentMethods { get; set; } = new();
        public List<DailyRevenueReport> DailyRevenue { get; set; } = new();

        public ReportsModel(IConfiguration configuration)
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
            LoadAllReports();
            return Page();
        }

        private void LoadAllReports()
        {
            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    // 1. System Overview
                    LoadSystemOverview(conn);

                    // 2. Revenue Summary
                    LoadRevenueSummary(conn);

                    // 3. Users Summary
                    LoadUsersSummary(conn);

                    // 4. Top Drivers
                    LoadTopDrivers(conn);

                    // 5. Popular Routes
                    LoadPopularRoutes(conn);

                    // 6. Payment Methods
                    LoadPaymentMethods(conn);

                    // 7. Daily Revenue
                    LoadDailyRevenue(conn);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Load Reports Error: {ex.Message}");
            }
        }

        private void LoadSystemOverview(SqlConnection conn)
        {
            string query = @"
                SELECT 
                    COUNT(*) as total_rides,
                    SUM(CASE WHEN status = 'completed' THEN 1 ELSE 0 END) as completed_rides
                FROM Ride";

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        TotalRides = reader.GetInt32(0);
                        CompletedRides = reader.GetInt32(1);
                        CompletionRate = TotalRides > 0 ? (CompletedRides * 100m) / TotalRides : 0;
                    }
                }
            }
        }

        private void LoadRevenueSummary(SqlConnection conn)
        {
            string query = @"
                SELECT 
                    SUM(fare) as total_revenue,
                    AVG(fare) as average_fare,
                    MAX(fare) as max_fare
                FROM Ride
                WHERE status = 'completed'";

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        TotalRevenue = reader.IsDBNull(0) ? 0 : reader.GetDecimal(0);
                        AverageFare = reader.IsDBNull(1) ? 0 : reader.GetDecimal(1);
                        MaxFare = reader.IsDBNull(2) ? 0 : reader.GetDecimal(2);
                    }
                }
            }
        }

        private void LoadUsersSummary(SqlConnection conn)
        {
            string query = @"
                SELECT 
                    (SELECT COUNT(*) FROM Passenger) as passengers,
                    (SELECT COUNT(*) FROM Driver) as drivers,
                    (SELECT COUNT(*) FROM Admin) as admins";

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        TotalPassengers = reader.GetInt32(0);
                        TotalDrivers = reader.GetInt32(1);
                        TotalAdmins = reader.GetInt32(2);
                    }
                }
            }
        }

        private void LoadTopDrivers(SqlConnection conn)
        {
            string query = @"
                SELECT TOP 5
                    D.name,
                    D.rating,
                    COUNT(R.ride_id) as ride_count,
                    SUM(R.fare) as total_earnings
                FROM Driver D
                LEFT JOIN Ride R ON D.driver_id = R.driver_id AND R.status = 'completed'
                GROUP BY D.driver_id, D.name, D.rating
                ORDER BY SUM(R.fare) DESC";

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        TopDrivers.Add(new DriverReport
                        {
                            Name = reader.GetString(0),
                            Rating = reader.GetDouble(1),
                            RideCount = reader.GetInt32(2),
                            TotalEarnings = reader.IsDBNull(3) ? 0 : reader.GetDecimal(3)
                        });
                    }
                }
            }
        }

        private void LoadPopularRoutes(SqlConnection conn)
        {
            string query = @"
                SELECT TOP 10
                    L1.street as start_location,
                    L2.street as end_location,
                    COUNT(R.ride_id) as times_used,
                    SUM(R.fare) as revenue
                FROM Route RT
                INNER JOIN Location L1 ON RT.start_location = L1.location_id
                INNER JOIN Location L2 ON RT.end_location = L2.location_id
                LEFT JOIN Ride R ON RT.route_id = R.route_id AND R.status = 'completed'
                GROUP BY RT.route_id, L1.street, L2.street
                ORDER BY COUNT(R.ride_id) DESC";

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        PopularRoutes.Add(new RouteReport
                        {
                            StartLocation = reader.GetString(0),
                            EndLocation = reader.GetString(1),
                            TimesUsed = reader.GetInt32(2),
                            Revenue = reader.IsDBNull(3) ? 0 : reader.GetDecimal(3)
                        });
                    }
                }
            }
        }

        private void LoadPaymentMethods(SqlConnection conn)
        {
            string query = @"
                SELECT 
                    method,
                    COUNT(*) as ride_count,
                    SUM(amount) as total_amount
                FROM Payment
                GROUP BY method
                ORDER BY SUM(amount) DESC";

            decimal totalAmount = 0;
            var tempPayments = new List<PaymentMethodReport>();

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var payment = new PaymentMethodReport
                        {
                            Method = reader.GetString(0),
                            RideCount = reader.GetInt32(1),
                            TotalAmount = reader.IsDBNull(2) ? 0 : reader.GetDecimal(2)
                        };
                        totalAmount += payment.TotalAmount;
                        tempPayments.Add(payment);
                    }
                }
            }

            // Calculate percentages
            foreach (var payment in tempPayments)
            {
                payment.Percentage = totalAmount > 0 ? (payment.TotalAmount / totalAmount) * 100 : 0;
                PaymentMethods.Add(payment);
            }
        }

        private void LoadDailyRevenue(SqlConnection conn)
        {
            string query = @"
                SELECT 
                    CAST(date AS DATE) as ride_date,
                    COUNT(*) as ride_count,
                    SUM(CASE WHEN status = 'completed' THEN 1 ELSE 0 END) as completed_count,
                    SUM(CASE WHEN status = 'completed' THEN fare ELSE 0 END) as revenue,
                    AVG(CASE WHEN status = 'completed' THEN fare ELSE NULL END) as average_fare
                FROM Ride
                GROUP BY CAST(date AS DATE)
                ORDER BY CAST(date AS DATE) DESC";

            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DailyRevenue.Add(new DailyRevenueReport
                        {
                            Date = reader.GetDateTime(0),
                            RideCount = reader.GetInt32(1),
                            CompletedCount = reader.GetInt32(2),
                            Revenue = reader.IsDBNull(3) ? 0 : reader.GetDecimal(3),
                            AverageFare = reader.IsDBNull(4) ? 0 : reader.GetDecimal(4)
                        });
                    }
                }
            }
        }

        public IActionResult OnPostLogout()
        {
            HttpContext.Session.Clear();
            return RedirectToPage("/Index");
        }
    }

    // Report Models
    public class DriverReport
    {
        public string Name { get; set; }
        public double Rating { get; set; }
        public int RideCount { get; set; }
        public decimal TotalEarnings { get; set; }
    }

    public class RouteReport
    {
        public string StartLocation { get; set; }
        public string EndLocation { get; set; }
        public int TimesUsed { get; set; }
        public decimal Revenue { get; set; }
    }

    public class PaymentMethodReport
    {
        public string Method { get; set; }
        public int RideCount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal Percentage { get; set; }
    }

    public class DailyRevenueReport
    {
        public DateTime Date { get; set; }
        public int RideCount { get; set; }
        public int CompletedCount { get; set; }
        public decimal Revenue { get; set; }
        public decimal AverageFare { get; set; }
    }
}