#if YX_GAME
using System;
using System.Globalization;
using CardDiy.Core;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace CardDiy.Game
{
    /// <summary>
    /// 高清透明底 PNG 导出器（基于游戏原生 UICaptureUtil.CaptureTransparentPng）。
    /// 支持：
    ///   1. 当前星级单卡透明 PNG（外围预留充足留白，完整保留 3 级祥云凸出外框不裁边）
    ///   2. 1/2/3 级三连图鉴透明 PNG（仿图二三张并排）
    /// 捕获时临时放大至最高 2x（自动限制在屏幕分辨率范围内，确保不触发“不在屏幕内”异常），截完即刻还原。
    /// </summary>
    public static class CardPngExporter
    {
        public static bool CaptureRectToPngFile(
            ModContext ctx,
            RectTransform sourceRect,
            string exportFolderName,
            string fileBaseName,
            float desiredScale,
            out string savedPath,
            out string error)
        {
            savedPath = null;
            error = null;
            if (sourceRect == null)
            {
                error = "预览节点尚未初始化";
                return false;
            }

            Canvas rootCanvas = Ui.FindRootCanvas();
            if (rootCanvas == null)
            {
                error = "未找到根 Canvas，无法截图";
                return false;
            }

            // 记下原位置与父节点，在捕获后无痕恢复
            Transform origParent = sourceRect.parent;
            int origSibling = sourceRect.GetSiblingIndex();
            Vector2 origAnchorMin = sourceRect.anchorMin;
            Vector2 origAnchorMax = sourceRect.anchorMax;
            Vector2 origPivot = sourceRect.pivot;
            Vector2 origAnchoredPos = sourceRect.anchoredPosition;
            Vector3 origScale = sourceRect.localScale;
            bool wasActive = sourceRect.gameObject.activeSelf;

            try
            {
                sourceRect.gameObject.SetActive(true);
                sourceRect.SetParent(rootCanvas.transform, false);
                sourceRect.SetAsLastSibling();
                sourceRect.anchorMin = new Vector2(0.5f, 0.5f);
                sourceRect.anchorMax = new Vector2(0.5f, 0.5f);
                sourceRect.pivot = new Vector2(0.5f, 0.5f);
                sourceRect.anchoredPosition = Vector2.zero;

                // 计算安全的高清倍率（目标 2x，但不超出画布可见范围的 92%）
                RectTransform canvasRt = rootCanvas.GetComponent<RectTransform>();
                float canvasW = canvasRt != null && canvasRt.rect.width > 100f ? canvasRt.rect.width : 1920f;
                float canvasH = canvasRt != null && canvasRt.rect.height > 100f ? canvasRt.rect.height : 1080f;
                float rectW = sourceRect.rect.width > 10f ? sourceRect.rect.width : 300f;
                float rectH = sourceRect.rect.height > 10f ? sourceRect.rect.height : 420f;

                float maxScaleX = (canvasW * 0.92f) / rectW;
                float maxScaleY = (canvasH * 0.92f) / rectH;
                float safeScale = desiredScale;
                if (safeScale > maxScaleX) safeScale = maxScaleX;
                if (safeScale > maxScaleY) safeScale = maxScaleY;
                if (safeScale < 0.5f) safeScale = 0.5f;

                sourceRect.localScale = new Vector3(safeScale, safeScale, 1f);
                Canvas.ForceUpdateCanvases();

                byte[] pngBytes = UICaptureUtil.CaptureTransparentPng(sourceRect);
                if (pngBytes == null || pngBytes.Length == 0)
                {
                    error = "透明截图返回空数据";
                    return false;
                }

                return DiyFileStorage.SavePngBytes(exportFolderName, fileBaseName, pngBytes, out savedPath, out error);
            }
            catch (Exception ex)
            {
                error = "导出高清 PNG 失败：" + ex.Message;
                if (ctx != null) ctx.Log.Warn(error);
                return false;
            }
            finally
            {
                if (sourceRect != null && origParent != null)
                {
                    sourceRect.SetParent(origParent, false);
                    sourceRect.SetSiblingIndex(origSibling);
                    sourceRect.anchorMin = origAnchorMin;
                    sourceRect.anchorMax = origAnchorMax;
                    sourceRect.pivot = origPivot;
                    sourceRect.anchoredPosition = origAnchoredPos;
                    sourceRect.localScale = origScale;
                    sourceRect.gameObject.SetActive(wasActive);
                    Canvas.ForceUpdateCanvases();
                }
            }
        }

        public static string BuildSinglePngName(DiyCard card)
        {
            if (card == null) return "diy_card";
            string star = card.StarLevel.ToString(CultureInfo.InvariantCulture) + "级";
            string name = string.IsNullOrEmpty(card.Name) ? card.Id : card.Name;
            string qual = DiyEnumNames.SkinQualityShortTag(card.SkinQuality);
            string qualSeg = qual.Length > 0 ? ("_" + qual) : "";
            return name + "_" + DiyEnumNames.RealmDisplay(card.Realm) + qualSeg + "_" + star;
        }

        public static string BuildTrioPngName(DiyCard card)
        {
            if (card == null) return "diy_card_trio";
            string name = string.IsNullOrEmpty(card.Name) ? card.Id : card.Name;
            string qual = DiyEnumNames.SkinQualityShortTag(card.SkinQuality);
            string qualSeg = qual.Length > 0 ? ("_" + qual) : "";
            return name + "_" + DiyEnumNames.RealmDisplay(card.Realm) + qualSeg + "_1-3级图鉴";
        }
    }
}
#endif
