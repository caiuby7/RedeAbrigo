using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Data;
using RedeAbrigo.Models;
using System.Collections.ObjectModel;

namespace RedeAbrigo.Views
{
    public partial class DashboardPage : ContentPage
    {
        public ObservableCollection<FamilyMember> RecentMembers { get; set; }

        public DashboardPage(RedeAbrigoDbContext context)
        {
            InitializeComponent();
            _context = context;
            
            // Dados da vida real vindos do DB
            LoadData();
        }

        private async void LoadData()
        {
            var members = await _context.FamilyMembers
                .OrderByDescending(m => m.CheckInDate)
                .Take(5)
                .ToListAsync();
                
            RecentMembers = new ObservableCollection<FamilyMember>(members);
            RecentMembersList.ItemsSource = RecentMembers;
        }

        private async void OnCheckInClicked(object sender, EventArgs e)
        {
            await Navigation.PushAsync(new CheckInPage(_context));
        }

        private readonly RedeAbrigoDbContext _context;
    }
}
