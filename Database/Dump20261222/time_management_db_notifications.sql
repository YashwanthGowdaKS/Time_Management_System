-- MySQL dump 10.13  Distrib 8.0.46, for Win64 (x86_64)
--
-- Host: localhost    Database: time_management_db
-- ------------------------------------------------------
-- Server version	8.0.46

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `notifications`
--

DROP TABLE IF EXISTS `notifications`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `notifications` (
  `notification_id` int NOT NULL AUTO_INCREMENT,
  `user_id` int NOT NULL,
  `message` varchar(255) NOT NULL,
  `notification_type` varchar(50) DEFAULT NULL,
  `is_read` tinyint(1) DEFAULT '0',
  `created_at` timestamp NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`notification_id`),
  KEY `user_id` (`user_id`),
  CONSTRAINT `notifications_ibfk_1` FOREIGN KEY (`user_id`) REFERENCES `users` (`user_id`)
) ENGINE=InnoDB AUTO_INCREMENT=75 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `notifications`
--

LOCK TABLES `notifications` WRITE;
/*!40000 ALTER TABLE `notifications` DISABLE KEYS */;
INSERT INTO `notifications` VALUES (1,6,'A new task \'API Development\' has been assigned to you. Reference files attached: 1.','TaskAssigned',1,'2026-12-10 04:41:33'),(3,6,'A new task \'devops\' has been assigned to you. No reference files were attached.','TaskAssigned',1,'2026-12-10 04:43:31'),(4,13,'Task \'devops\' was assigned to Hanish.','TaskAssigned',1,'2026-12-10 04:43:31'),(5,13,'Hanish submitted the task \'API Development\' with 1 attachment(s) for your approval.','TaskCompleted',1,'2026-12-10 04:45:33'),(6,13,'Hanish submitted the task \'devops\' for your approval without attachments.','TaskCompleted',1,'2026-12-10 04:45:36'),(7,6,'Your task \'devops\' has been approved by your manager.','TaskApproved',1,'2026-12-10 04:46:04'),(8,6,'Your task \'API Development\' was rejected by your manager. Reason: do research on it. Please make the corrections and resubmit it.','TaskRejected',1,'2026-12-10 04:46:26'),(9,13,'Hanish submitted the task \'API Development\' with 1 attachment(s) for your approval.','TaskCompleted',1,'2026-12-10 04:47:01'),(10,6,'Your task \'API Development\' has been approved by your manager.','TaskApproved',1,'2026-12-10 04:47:39'),(11,1,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(12,2,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(13,3,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(14,4,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(15,5,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(17,7,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(18,13,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',1,'2026-12-10 04:59:55'),(19,14,'COMPANY ANNOUNCEMENT: diwali celebration - to above subject, in our company we are going to celebrate the festivals in the second half, so all of you wear ethnic dress','Announcement',0,'2026-12-10 04:59:55'),(26,1,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(27,2,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(28,3,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(29,4,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(30,5,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(32,7,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(33,13,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',1,'2026-12-10 05:01:33'),(34,14,'IMPORTANT ANNOUNCEMENT: new year celebration - to the above ,we are going to celebrate new year','Announcement',0,'2026-12-10 05:01:33'),(41,13,'COMPANY ANNOUNCEMENT: aaaa - aaaa','Announcement',1,'2026-12-10 05:04:13'),(42,14,'COMPANY ANNOUNCEMENT: aaaa - aaaa','Announcement',0,'2026-12-10 05:04:13'),(45,13,'Task \'devops\' was assigned to Hanish.','TaskAssigned',1,'2026-12-10 07:13:22'),(46,13,'Hanish submitted the task \'devops\' for your approval without attachments.','TaskCompleted',1,'2026-12-10 07:14:01'),(49,13,'Task \'backend development\' was assigned to Hanish.','TaskAssigned',1,'2026-12-10 11:30:04'),(50,13,'Hanish submitted the task \'backend development\' for your approval without attachments.','TaskCompleted',1,'2026-12-10 11:30:14'),(52,6,'A new task \'devops\' has been assigned to you. No reference files were attached.','TaskAssigned',1,'2026-12-11 11:32:24'),(53,13,'Task \'devops\' was assigned to Hanish.','TaskAssigned',1,'2026-12-11 11:32:24'),(54,13,'Hanish submitted the task \'devops\' with 1 attachment(s) for your approval.','TaskCompleted',1,'2026-12-11 11:35:15'),(55,6,'Your task \'devops\' has been approved by your manager.','TaskApproved',1,'2026-12-11 11:35:35'),(56,1,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(57,2,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(58,3,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(59,4,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(60,5,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(61,6,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(62,7,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(63,13,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(64,14,'COMPANY ANNOUNCEMENT: gsadjk - styoiuehw','Announcement',0,'2026-12-14 09:57:21'),(71,6,'A new task \'update the features\' has been assigned to you. Reference files attached: 1.','TaskAssigned',0,'2026-12-14 10:01:18'),(72,13,'Task \'update the features\' was assigned to Hanish.','TaskAssigned',1,'2026-12-14 10:01:18'),(73,13,'Hanish submitted the task \'update the features\' with 1 attachment(s) for your approval.','TaskCompleted',1,'2026-12-14 10:02:58'),(74,6,'Your task \'update the features\' has been approved by your manager.','TaskApproved',0,'2026-12-14 10:03:51');
/*!40000 ALTER TABLE `notifications` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-22 14:33:56
