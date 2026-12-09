namespace WinStack.Models;

/**
 * @brief The base entity for all the database models.
 */
public class BaseEntity
{
    public DateTime? UpdatedAt { get; set; }

    ///<summary>
    /// Soft Delete flag.
    ///</summary>
    public virtual bool Deleted { get; set; } = false;
}
