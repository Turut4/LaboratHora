using System.ComponentModel.DataAnnotations;
using LaboratHora.Web.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace LaboratHora.Web.ViewModels;

public class CancelamentoVM
{
    public int AgendamentoId { get; set; }

    /// <summary>Resumo preenchido pelo controller para exibição na view.</summary>
    [ValidateNever]
    public Agendamento? Agendamento { get; set; }

    [Required(ErrorMessage = "A justificativa é obrigatória.")]
    [StringLength(300, MinimumLength = 5,
        ErrorMessage = "A justificativa deve ter entre 5 e 300 caracteres.")]
    [Display(Name = "Justificativa")]
    public string Justificativa { get; set; } = string.Empty;
}
