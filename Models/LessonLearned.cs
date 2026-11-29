namespace RedeAbrigo.Models
{
    public class LessonLearned
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        /// <summary>BoaPratica | Falha | Licao</summary>
        public string Kind { get; set; } = "Licao";
        public string Note { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
