using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AllInSect
{
    public sealed class RoomListRow : MonoBehaviour
    {
        [SerializeField] private Button join;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text detail;
        [SerializeField] private TMP_Text action;

        internal string RoomId { get; private set; }

        internal void Clicked(UnityAction select)
        {
            join.onClick.AddListener(GameAudio.PlayMenuClick);
            join.onClick.AddListener(select);
        }

        internal void Render(string id, string name, string host, int players, int capacity, string label, bool enabled)
        {
            RoomId = id;
            title.text = name;
            detail.text = string.IsNullOrEmpty(host) ? $"{players}/{capacity}" : $"{players}/{capacity}   ·   Host: {host}";
            action.text = label;
            join.interactable = enabled;
            gameObject.SetActive(true);
        }
    }
}
