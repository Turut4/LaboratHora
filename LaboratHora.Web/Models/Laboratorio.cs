using System.ComponentModel.DataAnnotations;

namespace LaboratHora.Web.Models;

public class Laboratorio
{
    public int Id { get; set; }

    [Required(ErrorMessage = "O número é obrigatório.")]
    [StringLength(20)]
    public string Numero { get; set; } = string.Empty;

    [Required(ErrorMessage = "A capacidade é obrigatória.")]
    [Range(1, int.MaxValue, ErrorMessage = "A capacidade deve ser maior que zero.")]
    public int Capacidade { get; set; }

    [StringLength(500)]
    public string? Equipamentos { get; set; }

    public ICollection<Agendamento> Agendamentos { get; set; } = new List<Agendamento>();
}
