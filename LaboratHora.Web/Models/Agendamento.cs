using System.ComponentModel.DataAnnotations;

namespace LaboratHora.Web.Models;

public class Agendamento
{
    public int Id { get; set; }

    [Required]
    public int UsuarioId { get; set; }

    public Usuario? Usuario { get; set; }

    [Required]
    public int LaboratorioId { get; set; }

    public Laboratorio? Laboratorio { get; set; }

    [Required]
    public DateOnly Data { get; set; }

    [Required]
    public TimeOnly HoraInicio { get; set; }

    [Required]
    public TimeOnly HoraFim { get; set; }

    [Required(ErrorMessage = "O motivo é obrigatório.")]
    [StringLength(300)]
    public string Motivo { get; set; } = string.Empty;

    [Required]
    public StatusAgendamento Status { get; set; } = StatusAgendamento.Confirmado;

    [StringLength(300)]
    public string? JustificativaCancelamento { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}
