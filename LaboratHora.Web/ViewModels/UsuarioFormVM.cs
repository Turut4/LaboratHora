using System.ComponentModel.DataAnnotations;
using LaboratHora.Web.Models;

namespace LaboratHora.Web.ViewModels;

public class UsuarioFormVM
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "O nome é obrigatório.")]
    [StringLength(100, ErrorMessage = "O nome deve ter no máximo 100 caracteres.")]
    [Display(Name = "Nome")]
    public string Nome { get; set; } = string.Empty;

    [Required(ErrorMessage = "O e-mail é obrigatório.")]
    [StringLength(150, ErrorMessage = "O e-mail deve ter no máximo 150 caracteres.")]
    [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
    [Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "A matrícula é obrigatória.")]
    [StringLength(30, ErrorMessage = "A matrícula deve ter no máximo 30 caracteres.")]
    [Display(Name = "Matrícula")]
    public string Matricula { get; set; } = string.Empty;

    [Required(ErrorMessage = "O papel é obrigatório.")]
    [EnumDataType(typeof(Papel), ErrorMessage = "Selecione um papel válido.")]
    [Display(Name = "Papel")]
    public Papel Papel { get; set; } = Papel.Professor;

    [DataType(DataType.Password)]
    [StringLength(100, ErrorMessage = "A senha deve ter no máximo 100 caracteres.")]
    [Display(Name = "Senha")]
    public string? Senha { get; set; }
}
