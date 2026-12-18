namespace VRC2Sbox.Extensions.Video.UI
{
	/// <summary>Code-behind of TvControlPanel.razor (the Razor part only renders <see cref="Model"/>).</summary>
	public partial class TvControlPanel
	{
		TvPanelModel m_Model;

		/// <summary>The TV being controlled; null hides the panel.</summary>
		public TvPanelModel Model
		{
			get => m_Model;
			set { m_Model = value; StateHasChanged(); }
		}
	}
}
