using System.ComponentModel.DataAnnotations;

namespace LaboratHora.Web.ViewModels;

public class AgendamentoFormVM
{
    public int Id { get; set; }

    // Só o Admin pode escolher; para Professor o controller força o usuário logado.
    [Display(Name = "Agendar para")]
    public int? UsuarioId { get; set; }

    [Required(ErrorMessage = "Selecione o laboratório.")]
    [Display(Name = "Laboratório")]
    public int? LaboratorioId { get; set; }

    [Required(ErrorMessage = "A data é obrigatória.")]
    [DataType(DataType.Date)]
    [Display(Name = "Data")]
    public DateOnly? Data { get; set; }

    [Required(ErrorMessage = "A hora de início é obrigatória.")]
    [DataType(DataType.Time)]
    [Display(Name = "Hora de início")]
    public TimeOnly? HoraInicio { get; set; }

    [Required(ErrorMessage = "A hora de fim é obrigatória.")]
    [DataType(DataType.Time)]
    [Display(Name = "Hora de fim")]
    public TimeOnly? HoraFim { get; set; }

    [Required(ErrorMessage = "O motivo é obrigatório.")]
    [StringLength(300, ErrorMessage = "O motivo deve ter no máximo 300 caracteres.")]
    [Display(Name = "Motivo")]
    public string Motivo { get; set; } = string.Empty;
}
