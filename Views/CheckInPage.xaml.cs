using RedeAbrigo.Data;
using RedeAbrigo.Models;
using RedeAbrigo.Services;
using Microsoft.EntityFrameworkCore;

namespace RedeAbrigo.Views
{
    public partial class CheckInPage : ContentPage
    {
        private readonly ShelterService _shelterService;
        private readonly RedeAbrigoDbContext _context;

        public CheckInPage(RedeAbrigoDbContext context)
        {
            InitializeComponent();
            _context = context;
            _shelterService = new ShelterService(context);
        }

        private async void OnConfirmClicked(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(FullNameEntry.Text) || string.IsNullOrWhiteSpace(DocumentEntry.Text))
            {
                await DisplayAlert("Erro", "Nome e Documento são obrigatórios.", "OK");
                return;
            }

            // Simulação: Pegamos o primeiro abrigo cadastrado para o demo
            var shelter = await _context.Shelters.FirstOrDefaultAsync();
            if (shelter == null)
            {
                await DisplayAlert("Erro", "Nenhum abrigo configurado no sistema.", "OK");
                return;
            }

            var newMember = new FamilyMember
            {
                Id = Guid.NewGuid(),
                ShelterId = shelter.Id,
                FullName = FullNameEntry.Text,
                DocumentNumber = DocumentEntry.Text,
                IsHeadOfFamily = IsHeadSwitch.IsToggled,
                SpecialNeeds = SpecialNeedsEntry.Text ?? string.Empty,
                Status = MemberStatus.CheckedIn,
                CheckInDate = DateTime.Now
            };

            var success = await _shelterService.CheckInMemberAsync(newMember);

            if (success)
            {
                await DisplayAlert("Sucesso", $"{newMember.FullName} registrado com sucesso!", "OK");
                await Navigation.PopAsync();
            }
            else
            {
                await DisplayAlert("Erro", "Não foi possível realizar o check-in. Verifique a lotação ou se o documento já existe.", "OK");
            }
        }

        private async void OnCancelClicked(object sender, EventArgs e)
        {
            await Navigation.PopAsync();
        }
    }
}
